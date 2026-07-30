using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SpotifyController.Api.Models;
using SpotifyController.Api.Session;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Handles Spotify OAuth authentication flow including login, callback, profile retrieval, and logout.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    /// <summary>
    /// Name of the cookie holding the OAuth state parameter.
    /// </summary>
    private const string OAuthStateCookieName = "oauth_state";

    /// <summary>
    /// How long the user has to complete Spotify's consent screen. Generous, because the
    /// failure mode is a confusing error that names CSRF when the real cause was time.
    /// </summary>
    private static readonly TimeSpan OAuthStateLifetime = TimeSpan.FromMinutes(30);

    private readonly ISpotifyAuthService AuthService;
    private readonly ISessionManager SessionManager;
    private readonly ILogger<AuthController> Logger;
    private readonly TimeSpan SessionCookieLifetime;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthController"/> class.
    /// </summary>
    /// <param name="authService">The Spotify authentication service.</param>
    /// <param name="sessionManager">The session manager interface.</param>
    /// <param name="sessionOptions">The session options.</param>
    /// <param name="logger">The logger instance.</param>
    public AuthController(
        ISpotifyAuthService authService,
        ISessionManager sessionManager,
        IOptions<SessionSettings> sessionOptions,
        ILogger<AuthController> logger)
    {
        AuthService = authService;
        SessionManager = sessionManager;
        Logger = logger;
        SessionCookieLifetime = TimeSpan.FromDays(sessionOptions.Value.IdleTimeoutDays);
    }

    /// <summary>
    /// Returns the Spotify authorization URL that the frontend should redirect the user to.
    /// Sets an httpOnly cookie with the OAuth state parameter for CSRF protection.
    /// </summary>
    /// <returns>A <see cref="LoginUrlResponse"/> containing the authorization URL.</returns>
    [HttpGet("login-url")]
    public ActionResult<LoginUrlResponse> GetLoginUrl()
    {
        var challenge = AuthService.CreateLoginChallenge();

        // The cookie is the authoritative copy of the state — it is deliberately not
        // echoed back in the response body.
        Response.Cookies.Append(OAuthStateCookieName, challenge.State, BuildStateCookieOptions(OAuthStateLifetime));

        return Ok(new LoginUrlResponse { Url = challenge.Url });
    }

    /// <summary>
    /// Exchanges an authorization code for Spotify tokens and creates a session.
    /// Sets an httpOnly cookie with the session ID.
    /// </summary>
    /// <param name="request">The callback request containing the authorization code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="SessionInfo"/> indicating the authentication result.</returns>
    [HttpPost("callback")]
    public async Task<ActionResult<SessionInfo>> HandleCallback(
        [FromBody] AuthCallbackRequest request,
        CancellationToken cancellationToken)
    {
        var returnedState = Request.Query["state"].FirstOrDefault();
        var storedState = Request.Cookies[OAuthStateCookieName];

        // Delete the state cookie regardless of outcome — the code is single-use either way.
        Response.Cookies.Delete(OAuthStateCookieName, BuildStateCookieOptions(null));

        if (string.IsNullOrEmpty(storedState))
        {
            // The cookie is gone. Overwhelmingly this means the login sat unfinished past
            // the cookie's lifetime, so say that rather than crying CSRF.
            Logger.LogWarning("OAuth state cookie missing — login likely expired");
            return BadRequest(new ApiErrorResponse
            {
                Error = "Login took too long, please try again.",
                Code = "OAUTH_STATE_EXPIRED"
            });
        }

        if (string.IsNullOrEmpty(returnedState) || returnedState != storedState)
        {
            Logger.LogWarning("OAuth state mismatch — possible CSRF attempt");
            return BadRequest(new ApiErrorResponse
            {
                Error = "Invalid OAuth state. Please try logging in again.",
                Code = "OAUTH_STATE_MISMATCH"
            });
        }

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return BadRequest(new ApiErrorResponse { Error = "Authorization code is required." });
        }

        try
        {
            var tokens = await AuthService.ExchangeCodeAsync(request.Code, cancellationToken);
            var sessionId = SessionManager.CreateSession(tokens);

            var profile = await AuthService.GetCurrentUserAsync(tokens.AccessToken, cancellationToken);

            SessionCookies.Set(Response, sessionId, SessionCookieLifetime);

            Logger.LogInformation("Session created for user: {DisplayName}", profile.DisplayName);

            return Ok(new SessionInfo
            {
                IsAuthenticated = true,
                DisplayName = profile.DisplayName
            });
        }
        catch (Exception ex) when (ex is SpotifyAuthException or SpotifyApiException or HttpRequestException)
        {
            Logger.LogError(ex, "Failed to exchange authorization code");
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new ApiErrorResponse { Error = "Failed to authenticate with Spotify. Please try again." });
        }
    }

    /// <summary>
    /// Returns the current user's Spotify profile if a valid session exists.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The user's Spotify profile.</returns>
    [HttpGet("me")]
    public async Task<ActionResult<SpotifyUserProfile>> GetCurrentUser(CancellationToken cancellationToken)
    {
        var sessionId = SessionCookies.Read(Request);
        if (sessionId == null)
        {
            return Unauthorized(new ApiErrorResponse { Error = "No active session." });
        }

        var tokens = SessionManager.GetTokens(sessionId);
        if (tokens == null)
        {
            SessionCookies.Clear(Response);
            return Unauthorized(new ApiErrorResponse { Error = "Session expired." });
        }

        try
        {
            if (SessionManager.IsTokenExpired(sessionId))
            {
                tokens = await RefreshUnderLockAsync(sessionId, tokens, cancellationToken);
            }

            var profile = await AuthService.GetCurrentUserAsync(tokens.AccessToken, cancellationToken);

            // Renew the browser's cookie before it can lapse under an idle kiosk.
            if (SessionManager.TouchSession(sessionId))
            {
                SessionCookies.Set(Response, sessionId, SessionCookieLifetime);
            }

            return Ok(profile);
        }
        catch (SpotifyAuthException ex) when (ex.IsGrantRejected)
        {
            Logger.LogWarning(ex, "Spotify rejected the refresh token — destroying session");
            SessionManager.RemoveSession(sessionId);
            SessionCookies.Clear(Response);
            return Unauthorized(new ApiErrorResponse { Error = "Session expired. Please log in again." });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Anything else is transient. The session stays exactly where it is.
            Logger.LogWarning(ex, "Could not fetch user profile — session left intact");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new ApiErrorResponse { Error = "Could not reach Spotify. Retrying shortly." });
        }
    }

    /// <summary>
    /// Logs the user out by removing their session and clearing the session cookie.
    /// </summary>
    /// <returns>A success message.</returns>
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        var sessionId = SessionCookies.Read(Request);
        if (sessionId != null)
        {
            SessionManager.RemoveSession(sessionId);
            Logger.LogInformation("Session removed");
        }

        SessionCookies.Clear(Response);
        return Ok(new { Message = "Logged out successfully." });
    }

    /// <summary>
    /// Refreshes the access token under the per-session lock, reusing another request's
    /// result if it won the race.
    /// </summary>
    private async Task<SpotifyTokenResponse> RefreshUnderLockAsync(
        string sessionId,
        SpotifyTokenResponse tokens,
        CancellationToken cancellationToken)
    {
        using var refreshLock = await SessionManager.AcquireRefreshLockAsync(sessionId, cancellationToken);

        var current = SessionManager.GetTokens(sessionId) ?? tokens;
        if (!SessionManager.IsTokenExpired(sessionId))
        {
            return current;
        }

        Logger.LogInformation("Refreshing Spotify access token");
        var newTokens = await AuthService.RefreshTokenAsync(current.RefreshToken, cancellationToken);
        SessionManager.UpdateTokens(sessionId, newTokens);
        return newTokens;
    }

    /// <summary>
    /// Builds options for the short-lived OAuth state cookie. Attributes other than
    /// <c>MaxAge</c> must match between the write and the delete.
    /// </summary>
    private static CookieOptions BuildStateCookieOptions(TimeSpan? lifetime)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = false,
            Path = "/",
            MaxAge = lifetime
        };
    }
}
