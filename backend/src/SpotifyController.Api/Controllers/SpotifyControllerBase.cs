using Microsoft.AspNetCore.Mvc;
using SpotifyController.Api.Constants;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Base controller providing shared session validation and token refresh logic
/// for all Spotify-authenticated endpoints.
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
    /// Initializes a new instance of the <see cref="SpotifyControllerBase"/> class.
    /// </summary>
    /// <param name="sessionManager">The session manager interface.</param>
    /// <param name="authService">The Spotify authentication service.</param>
    /// <param name="logger">The logger instance.</param>
    protected SpotifyControllerBase(
        ISessionManager sessionManager,
        ISpotifyAuthService authService,
        ILogger logger)
    {
        SessionManager = sessionManager;
        AuthService = authService;
        Logger = logger;
    }

    /// <summary>
    /// Validates the current session and returns a valid (possibly refreshed) access token.
    /// Returns null if the session is invalid or expired beyond recovery.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A valid access token, or null if unauthorized.</returns>
    protected async Task<string?> GetValidatedTokenAsync(CancellationToken cancellationToken)
    {
        var sessionId = GetSessionId();
        if (sessionId == null)
        {
            return null;
        }

        var tokens = SessionManager.GetTokens(sessionId);
        if (tokens == null)
        {
            ClearSessionCookie();
            return null;
        }

        if (SessionManager.IsTokenExpired(sessionId))
        {
            Logger.LogInformation("Access token near expiry, refreshing...");
            try
            {
                var newTokens = await AuthService.RefreshTokenAsync(tokens.RefreshToken, cancellationToken);
                SessionManager.UpdateTokens(sessionId, newTokens);
                return newTokens.AccessToken;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Token refresh failed during validation");
                SessionManager.RemoveSession(sessionId);
                ClearSessionCookie();
                return null;
            }
        }

        return tokens.AccessToken;
    }

    /// <summary>
    /// Attempts a single token refresh and returns the new access token.
    /// Used when Spotify returns 401 during an API call, indicating the token may have expired
    /// between validation and the actual request.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A refreshed access token, or null if refresh fails.</returns>
    protected async Task<string?> TryRefreshTokenAsync(CancellationToken cancellationToken)
    {
        var sessionId = GetSessionId();
        if (sessionId == null)
        {
            return null;
        }

        var tokens = SessionManager.GetTokens(sessionId);
        if (tokens == null)
        {
            return null;
        }

        try
        {
            var newTokens = await AuthService.RefreshTokenAsync(tokens.RefreshToken, cancellationToken);
            SessionManager.UpdateTokens(sessionId, newTokens);
            return newTokens.AccessToken;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Token refresh retry failed");
            SessionManager.RemoveSession(sessionId);
            ClearSessionCookie();
            return null;
        }
    }

    /// <summary>
    /// Extracts the session ID from the httpOnly cookie.
    /// </summary>
    /// <returns>The session ID, or null if not present.</returns>
    protected string? GetSessionId()
    {
        return Request.Cookies.TryGetValue(AuthConstants.SessionCookieName, out var sessionId) ? sessionId : null;
    }

    /// <summary>
    /// Clears the session cookie from the response.
    /// </summary>
    protected void ClearSessionCookie()
    {
        Response.Cookies.Delete(AuthConstants.SessionCookieName, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = false,
            Path = "/"
        });
    }

    /// <summary>
    /// Creates a 429 (Too Many Requests) response with the Retry-After header from a rate limit exception.
    /// </summary>
    /// <param name="ex">The rate limit exception containing the Retry-After value.</param>
    /// <returns>An ObjectResult with status 429.</returns>
    protected ObjectResult RateLimitResponse(SpotifyRateLimitException ex)
    {
        Response.Headers["Retry-After"] = ex.RetryAfterSeconds.ToString();
        return StatusCode(429, new { Error = ex.Message });
    }
}
