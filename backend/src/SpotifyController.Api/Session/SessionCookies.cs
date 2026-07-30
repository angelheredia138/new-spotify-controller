using SpotifyController.Api.Constants;

namespace SpotifyController.Api.Session;

/// <summary>
/// Reads and writes the httpOnly session cookie.
/// <para>
/// Defined once so the cookie's attributes cannot drift between the place that writes it
/// and the places that clear it — a mismatch on <c>Path</c> or <c>SameSite</c> silently
/// leaves a stale cookie behind on logout.
/// </para>
/// </summary>
public static class SessionCookies
{
    /// <summary>
    /// Reads the session ID from the request, or null when the cookie is absent.
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <returns>The session ID, or null.</returns>
    public static string? Read(HttpRequest request)
    {
        return request.Cookies.TryGetValue(AuthConstants.SessionCookieName, out var sessionId)
               && !string.IsNullOrEmpty(sessionId)
            ? sessionId
            : null;
    }

    /// <summary>
    /// Writes the session cookie with the given lifetime.
    /// </summary>
    /// <param name="response">The outgoing response.</param>
    /// <param name="sessionId">The session ID to store.</param>
    /// <param name="lifetime">
    /// How long the browser should keep the cookie. This must comfortably outlive the
    /// Spotify access token: the access token is refreshed server-side, and a browser that
    /// has dropped its cookie has nothing left to present regardless of how healthy the
    /// refresh token is.
    /// </param>
    public static void Set(HttpResponse response, string sessionId, TimeSpan lifetime)
    {
        response.Cookies.Append(AuthConstants.SessionCookieName, sessionId, BuildOptions(lifetime));
    }

    /// <summary>
    /// Clears the session cookie.
    /// </summary>
    /// <param name="response">The outgoing response.</param>
    public static void Clear(HttpResponse response)
    {
        response.Cookies.Delete(AuthConstants.SessionCookieName, BuildOptions(null));
    }

    /// <summary>
    /// Builds the cookie options. Attributes other than <c>MaxAge</c> must match exactly
    /// between writes and deletes for the browser to treat them as the same cookie.
    /// </summary>
    private static CookieOptions BuildOptions(TimeSpan? lifetime)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = false, // Served over plain HTTP on the LAN.
            Path = "/",
            MaxAge = lifetime
        };
    }
}
