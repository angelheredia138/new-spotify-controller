using Microsoft.AspNetCore.Mvc;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Session;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Handles Spotify OAuth authentication flow including login, callback, profile retrieval, and logout.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly ISpotifyAuthService AuthService;
    private readonly ISessionManager SessionManager;
    private readonly InMemorySessionManager SessionStore;
    private readonly ILogger<AuthController> Logger;

    private const string SessionCookieName = "spotify_session";

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthController"/> class.
    /// </summary>
    /// <param name="authService">The Spotify authentication service.</param>
    /// <param name="sessionManager">The session manager interface.</param>
    /// <param name="sessionStore">The concrete session store for expiry checks.</param>
    /// <param name="logger">The logger instance.</param>
    public AuthController(
        ISpotifyAuthService authService,
        ISessionManager sessionManager,
        InMemorySessionManager sessionStore,
        ILogger<AuthController> logger)
    {
        AuthService = authService;
        SessionManager = sessionManager;
        SessionStore = sessionStore;
        Logger = logger;
    }

    /// <summary>
    /// Returns the Spotify authorization URL that the frontend should redirect the user to.
    /// </summary>
    /// <returns>A <see cref="LoginUrlResponse"/> containing the authorization URL.</returns>
    [HttpGet("login-url")]
    public ActionResult<LoginUrlResponse> GetLoginUrl()
    {
        var response = AuthService.GetLoginUrl();
        return Ok(response);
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
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return BadRequest(new { Error = "Authorization code is required." });
        }

        try
        {
            var tokens = await AuthService.ExchangeCodeAsync(request.Code, cancellationToken);
            var sessionId = SessionManager.CreateSession(tokens);

            // Fetch user profile to include in session info.
            var profile = await AuthService.GetCurrentUserAsync(tokens.AccessToken, cancellationToken);

            SetSessionCookie(sessionId);

            Logger.LogInformation("Session created for user: {DisplayName}", profile.DisplayName);

            return Ok(new SessionInfo
            {
                IsAuthenticated = true,
                DisplayName = profile.DisplayName
            });
        }
        catch (HttpRequestException ex)
        {
            Logger.LogError(ex, "Failed to exchange authorization code");
            return StatusCode(502, new { Error = "Failed to authenticate with Spotify. Please try again." });
        }
    }

    /// <summary>
    /// Returns the current user's Spotify profile if a valid session exists.
    /// Transparently refreshes the access token if it is near expiry.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The user's Spotify profile.</returns>
    [HttpGet("me")]
    public async Task<ActionResult<SpotifyUserProfile>> GetCurrentUser(CancellationToken cancellationToken)
    {
        var sessionId = GetSessionId();
        if (sessionId == null)
        {
            return Unauthorized(new { Error = "No active session." });
        }

        var tokens = SessionManager.GetTokens(sessionId);
        if (tokens == null)
        {
            ClearSessionCookie();
            return Unauthorized(new { Error = "Session expired." });
        }

        try
        {
            // Transparently refresh the token if it's near expiry.
            if (SessionStore.IsTokenExpired(sessionId))
            {
                Logger.LogInformation("Access token near expiry, refreshing...");
                var newTokens = await AuthService.RefreshTokenAsync(tokens.RefreshToken, cancellationToken);
                SessionManager.UpdateTokens(sessionId, newTokens);
                tokens = newTokens;
            }

            var profile = await AuthService.GetCurrentUserAsync(tokens.AccessToken, cancellationToken);
            return Ok(profile);
        }
        catch (HttpRequestException ex)
        {
            Logger.LogError(ex, "Failed to fetch user profile");

            // If the token is invalid, try refreshing once.
            try
            {
                var newTokens = await AuthService.RefreshTokenAsync(tokens.RefreshToken, cancellationToken);
                SessionManager.UpdateTokens(sessionId, newTokens);
                var profile = await AuthService.GetCurrentUserAsync(newTokens.AccessToken, cancellationToken);
                return Ok(profile);
            }
            catch (Exception refreshEx)
            {
                Logger.LogError(refreshEx, "Token refresh also failed, clearing session");
                SessionManager.RemoveSession(sessionId);
                ClearSessionCookie();
                return Unauthorized(new { Error = "Session expired. Please log in again." });
            }
        }
    }

    /// <summary>
    /// Logs the user out by removing their session and clearing the session cookie.
    /// </summary>
    /// <returns>A success message.</returns>
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        var sessionId = GetSessionId();
        if (sessionId != null)
        {
            SessionManager.RemoveSession(sessionId);
            Logger.LogInformation("Session removed");
        }

        ClearSessionCookie();
        return Ok(new { Message = "Logged out successfully." });
    }

    /// <summary>
    /// Extracts the session ID from the httpOnly cookie.
    /// </summary>
    private string? GetSessionId()
    {
        return Request.Cookies.TryGetValue(SessionCookieName, out var sessionId) ? sessionId : null;
    }

    /// <summary>
    /// Sets the httpOnly session cookie.
    /// </summary>
    private void SetSessionCookie(string sessionId)
    {
        Response.Cookies.Append(SessionCookieName, sessionId, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = false, // Running locally over HTTP
            Path = "/",
            MaxAge = TimeSpan.FromDays(7)
        });
    }

    /// <summary>
    /// Clears the session cookie.
    /// </summary>
    private void ClearSessionCookie()
    {
        Response.Cookies.Delete(SessionCookieName, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = false,
            Path = "/"
        });
    }
}
