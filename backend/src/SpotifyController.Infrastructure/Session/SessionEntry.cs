using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Session;

/// <summary>
/// Tracks tokens and lifetimes for a given session.
/// <para>
/// The access token's expiry and the session's own lifetime are deliberately separate.
/// Conflating them destroys the long-lived refresh token roughly an hour after login —
/// at exactly the moment it exists to be used.
/// </para>
/// </summary>
public class SessionEntry
{
    /// <summary>
    /// The stored Spotify tokens.
    /// </summary>
    public SpotifyTokenResponse Tokens { get; set; } = new();

    /// <summary>
    /// When the session was created.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// When the current Spotify access token expires. Used <em>only</em> to decide when
    /// to refresh — never to decide whether the session is still alive.
    /// </summary>
    public DateTime AccessTokenExpiresAt { get; set; }

    /// <summary>
    /// When the session was last used. Drives the idle timeout that governs the
    /// session's actual lifetime.
    /// </summary>
    public DateTime LastAccessedAt { get; set; }

    /// <summary>
    /// When the session cookie was last written to the browser. Used to decide when a
    /// sliding renewal is due, so renewal does not fire on every poll.
    /// </summary>
    public DateTime CookieIssuedAt { get; set; }
}
