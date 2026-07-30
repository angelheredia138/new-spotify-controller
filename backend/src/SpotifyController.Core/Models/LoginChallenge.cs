namespace SpotifyController.Core.Models;

/// <summary>
/// The authorize URL together with the OAuth state that must be stored as a cookie
/// before the user is sent to Spotify.
/// <para>
/// Kept separate from <see cref="LoginUrlResponse"/> so the state stays server-side: the
/// API layer stores it in an httpOnly cookie and returns only the URL to the browser.
/// </para>
/// </summary>
public class LoginChallenge
{
    /// <summary>
    /// The full Spotify authorize URL the user should be redirected to.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// The OAuth state parameter used for CSRF protection.
    /// </summary>
    public string State { get; set; } = string.Empty;
}
