using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Session;

/// <summary>
/// Tracks tokens and their expiry for a given session.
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
    /// When the access token expires.
    /// </summary>
    public DateTime ExpiresAt { get; set; }
}
