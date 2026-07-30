namespace SpotifyController.Core.Models;

/// <summary>
/// A session as written to durable storage, so a restart or a reboot does not force
/// the user to authenticate again.
/// </summary>
public class PersistedSession
{
    /// <summary>
    /// The session identifier held by the browser's cookie. Preserved across restarts so
    /// the cookie the kiosk already holds keeps working.
    /// </summary>
    public string SessionId { get; set; } = string.Empty;

    /// <summary>
    /// The stored Spotify tokens. The refresh token is the part that matters — the access
    /// token will normally be expired by the time this is read back.
    /// </summary>
    public SpotifyTokenResponse Tokens { get; set; } = new();

    /// <summary>
    /// When the session was originally created.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// When the access token expires.
    /// </summary>
    public DateTime AccessTokenExpiresAt { get; set; }

    /// <summary>
    /// When the session was last used, as of the last write.
    /// </summary>
    public DateTime LastAccessedAt { get; set; }
}
