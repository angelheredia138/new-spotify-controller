using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SpotifyController.Api.Models;
using SpotifyController.Api.Session;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Base controller providing session validation, token refresh and error mapping for all
/// Spotify-authenticated endpoints.
/// <para>
/// Every authenticated action runs through <see cref="ExecuteAsync{T}"/>. That is the
/// point: the rules about which failures may destroy a session, which may trigger a
/// refresh, and how each maps to a status code are subtle enough that having thirteen
/// copies of them guaranteed they would disagree.
/// </para>
/// </summary>
[ApiController]
public abstract class SpotifyControllerBase : ControllerBase
{
    /// <summary>
    /// The session manager used to retrieve and update session tokens.
    /// </summary>
    protected ISessionManager SessionManager { get; }

    /// <summary>
    /// The Spotify auth service used for token refresh operations.
    /// </summary>
    protected ISpotifyAuthService AuthService { get; }

    /// <summary>
    /// The logger instance for the derived controller.
    /// </summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// How long a freshly written session cookie should live.
    /// </summary>
    protected TimeSpan SessionCookieLifetime { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="SpotifyControllerBase"/> class.
    /// </summary>
    /// <param name="sessionManager">The session manager interface.</param>
    /// <param name="authService">The Spotify authentication service.</param>
    /// <param name="sessionOptions">The session options.</param>
    /// <param name="logger">The logger instance.</param>
    protected SpotifyControllerBase(
        ISessionManager sessionManager,
        ISpotifyAuthService authService,
        IOptions<SessionSettings> sessionOptions,
        ILogger logger)
    {
        SessionManager = sessionManager;
        AuthService = authService;
        Logger = logger;
        SessionCookieLifetime = TimeSpan.FromDays(sessionOptions.Value.IdleTimeoutDays);
    }

    /// <summary>
    /// Runs an authenticated Spotify operation: validate the session, execute, retry once
    /// if Spotify rejects the token, and map any failure to an appropriate status code.
    /// </summary>
    /// <typeparam name="T">The operation's result type.</typeparam>
    /// <param name="operation">The Spotify call, given a valid access token.</param>
    /// <param name="onSuccess">Builds the success response from the operation's result.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The mapped action result.</returns>
    protected async Task<IActionResult> ExecuteAsync<T>(
        Func<string, CancellationToken, Task<T>> operation,
        Func<T, IActionResult> onSuccess,
        CancellationToken cancellationToken)
    {
        var sessionId = SessionCookies.Read(Request);
        if (sessionId == null)
        {
            return NoSessionResult();
        }

        var token = await ResolveAccessTokenAsync(sessionId, staleAccessToken: null, cancellationToken);
        if (token.Outcome != TokenOutcome.Ok)
        {
            return TokenFailureResult(token.Outcome);
        }

        RenewSessionCookieIfDue(sessionId);

        try
        {
            return onSuccess(await operation(token.AccessToken!, cancellationToken));
        }
        catch (SpotifyApiException ex) when (ex.IsUnauthorized)
        {
            // The access token expired between validation and the call. Refresh once —
            // never in a loop — and try again.
            Logger.LogInformation("Spotify rejected the access token; refreshing and retrying once");

            var refreshed = await ResolveAccessTokenAsync(sessionId, token.AccessToken, cancellationToken);
            if (refreshed.Outcome != TokenOutcome.Ok)
            {
                return TokenFailureResult(refreshed.Outcome);
            }

            try
            {
                return onSuccess(await operation(refreshed.AccessToken!, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception retryEx)
            {
                return MapFailure(retryEx);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The client went away. Not an auth failure, not a server error.
            throw;
        }
        catch (Exception ex)
        {
            return MapFailure(ex);
        }
    }

    /// <summary>
    /// Runs an authenticated Spotify command that produces no value.
    /// </summary>
    /// <param name="operation">The Spotify call, given a valid access token.</param>
    /// <param name="onSuccess">Builds the success response.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The mapped action result.</returns>
    protected Task<IActionResult> ExecuteAsync(
        Func<string, CancellationToken, Task> operation,
        Func<IActionResult> onSuccess,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync<object?>(
            async (accessToken, ct) =>
            {
                await operation(accessToken, ct);
                return null;
            },
            _ => onSuccess(),
            cancellationToken);
    }

    /// <summary>
    /// Returns a valid access token for the session, refreshing under the per-session lock
    /// if required.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="staleAccessToken">
    /// The token Spotify just rejected, forcing a refresh. Null for the ordinary path,
    /// where expiry alone decides.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task<TokenResult> ResolveAccessTokenAsync(
        string sessionId,
        string? staleAccessToken,
        CancellationToken cancellationToken)
    {
        var tokens = SessionManager.GetTokens(sessionId);
        if (tokens == null)
        {
            SessionCookies.Clear(Response);
            return TokenResult.Unauthorized();
        }

        if (staleAccessToken == null && !SessionManager.IsTokenExpired(sessionId))
        {
            return TokenResult.Ok(tokens.AccessToken);
        }

        return await RefreshAccessTokenAsync(sessionId, staleAccessToken, cancellationToken);
    }

    /// <summary>
    /// Refreshes the access token under the per-session lock.
    /// <para>
    /// The lock is what keeps the client's parallel requests from each calling Spotify's
    /// token endpoint at the same instant. Whoever wins the race writes the new token;
    /// everyone else re-checks inside the lock and reuses it.
    /// </para>
    /// </summary>
    private async Task<TokenResult> RefreshAccessTokenAsync(
        string sessionId,
        string? staleAccessToken,
        CancellationToken cancellationToken)
    {
        using var refreshLock = await SessionManager.AcquireRefreshLockAsync(sessionId, cancellationToken);

        var tokens = SessionManager.GetTokens(sessionId);
        if (tokens == null)
        {
            SessionCookies.Clear(Response);
            return TokenResult.Unauthorized();
        }

        var alreadyRefreshed = staleAccessToken != null
            ? !string.Equals(tokens.AccessToken, staleAccessToken, StringComparison.Ordinal)
            : !SessionManager.IsTokenExpired(sessionId);

        if (alreadyRefreshed)
        {
            return TokenResult.Ok(tokens.AccessToken);
        }

        try
        {
            Logger.LogInformation("Refreshing Spotify access token");
            var newTokens = await AuthService.RefreshTokenAsync(tokens.RefreshToken, cancellationToken);
            SessionManager.UpdateTokens(sessionId, newTokens);
            return TokenResult.Ok(newTokens.AccessToken);
        }
        catch (SpotifyAuthException ex) when (ex.IsGrantRejected)
        {
            // The only condition that may destroy a session. Everything else is transient,
            // and a two-second Wi-Fi drop must not log an appliance out permanently.
            Logger.LogWarning(ex, "Spotify rejected the refresh token — destroying session");
            SessionManager.RemoveSession(sessionId);
            SessionCookies.Clear(Response);
            return TokenResult.Unauthorized();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Token refresh failed transiently — session left intact");
            return TokenResult.Unavailable();
        }
    }

    /// <summary>
    /// Re-issues the session cookie when it is past its renewal threshold, so an
    /// always-on client never reaches the cookie's expiry.
    /// </summary>
    private void RenewSessionCookieIfDue(string sessionId)
    {
        if (SessionManager.TouchSession(sessionId))
        {
            Logger.LogInformation("Renewing session cookie");
            SessionCookies.Set(Response, sessionId, SessionCookieLifetime);
        }
    }

    /// <summary>
    /// Maps an exception thrown by a Spotify operation to a status code.
    /// </summary>
    private IActionResult MapFailure(Exception exception)
    {
        switch (exception)
        {
            case SpotifyRateLimitException rateLimit:
                return RateLimitResponse(rateLimit);

            case SpotifyApiException api when api.IsNoActiveDevice:
                // Routine, not exceptional: the target device's client has idled out.
                // Emphatically not an auth problem — it must never end the session.
                Logger.LogInformation("Spotify reports no active device");
                return Conflict(new ApiErrorResponse
                {
                    Error = "No active Spotify device — start playback on your PC.",
                    Code = Core.Constants.SpotifyConstants.NoActiveDeviceReason
                });

            case SpotifyApiException api when api.IsUnauthorized:
                // Still rejected after a successful refresh. Report it, but leave the
                // session alone — only a rejected grant is proof the session is dead.
                Logger.LogWarning(api, "Spotify rejected the access token after refresh");
                return Unauthorized(new ApiErrorResponse { Error = "Spotify rejected the request." });

            case SpotifyApiException api when api.IsTransient:
                Logger.LogWarning(api, "Spotify returned a server error");
                return UnavailableResult();

            case SpotifyApiException api:
                Logger.LogWarning(api, "Spotify returned {StatusCode}", api.StatusCode);
                return StatusCode((int)api.StatusCode, new ApiErrorResponse { Error = api.Message });

            case SpotifyAuthException or HttpRequestException or TaskCanceledException:
                Logger.LogWarning(exception, "Could not reach Spotify");
                return UnavailableResult();

            default:
                Logger.LogError(exception, "Unexpected failure handling Spotify request");
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new ApiErrorResponse { Error = "An unexpected error occurred." });
        }
    }

    /// <summary>
    /// Maps a non-successful token resolution to a status code.
    /// </summary>
    private IActionResult TokenFailureResult(TokenOutcome outcome)
    {
        return outcome == TokenOutcome.Unauthorized
            ? Unauthorized(new ApiErrorResponse { Error = "Session expired. Please log in again." })
            : UnavailableResult();
    }

    /// <summary>
    /// The response for a request that carried no session cookie.
    /// </summary>
    private IActionResult NoSessionResult()
    {
        return Unauthorized(new ApiErrorResponse { Error = "No active session." });
    }

    /// <summary>
    /// The response for a transient upstream failure. The session is intact and the
    /// client should simply try again.
    /// </summary>
    private IActionResult UnavailableResult()
    {
        return StatusCode(
            StatusCodes.Status503ServiceUnavailable,
            new ApiErrorResponse { Error = "Could not reach Spotify. Retrying shortly." });
    }

    /// <summary>
    /// Creates a 429 (Too Many Requests) response with the Retry-After header from a rate limit exception.
    /// </summary>
    /// <param name="ex">The rate limit exception containing the Retry-After value.</param>
    /// <returns>An ObjectResult with status 429.</returns>
    protected ObjectResult RateLimitResponse(SpotifyRateLimitException ex)
    {
        Response.Headers["Retry-After"] = ex.RetryAfterSeconds.ToString();
        return StatusCode(
            StatusCodes.Status429TooManyRequests,
            new ApiErrorResponse { Error = ex.Message, Code = "RATE_LIMITED" });
    }

    /// <summary>
    /// The outcome of resolving an access token for a session.
    /// </summary>
    protected enum TokenOutcome
    {
        /// <summary>A valid access token is available.</summary>
        Ok,

        /// <summary>The session is gone or Spotify permanently rejected its grant.</summary>
        Unauthorized,

        /// <summary>Spotify could not be reached. The session is intact; retry later.</summary>
        Unavailable
    }

    /// <summary>
    /// The result of resolving an access token.
    /// </summary>
    /// <param name="Outcome">What happened.</param>
    /// <param name="AccessToken">The token, set only when <paramref name="Outcome"/> is <see cref="TokenOutcome.Ok"/>.</param>
    protected readonly record struct TokenResult(TokenOutcome Outcome, string? AccessToken)
    {
        /// <summary>Creates a successful result.</summary>
        /// <param name="accessToken">The valid access token.</param>
        public static TokenResult Ok(string accessToken) => new(TokenOutcome.Ok, accessToken);

        /// <summary>Creates a result indicating the session is no longer usable.</summary>
        public static TokenResult Unauthorized() => new(TokenOutcome.Unauthorized, null);

        /// <summary>Creates a result indicating Spotify was unreachable.</summary>
        public static TokenResult Unavailable() => new(TokenOutcome.Unavailable, null);
    }
}
