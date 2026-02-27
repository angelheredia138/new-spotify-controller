using System.Collections.Concurrent;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Session;

/// <summary>
/// In-memory session manager for a single-user application.
/// Stores Spotify tokens keyed by a generated session ID (GUID).
/// </summary>
public class InMemorySessionManager : ISessionManager
{
    private readonly ConcurrentDictionary<string, SessionEntry> Sessions = new();

    /// <inheritdoc />
    public string CreateSession(SpotifyTokenResponse tokens)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        var entry = new SessionEntry
        {
            Tokens = tokens,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddSeconds(tokens.ExpiresIn)
        };

        Sessions[sessionId] = entry;
        return sessionId;
    }

    /// <inheritdoc />
    public SpotifyTokenResponse? GetTokens(string sessionId)
    {
        return Sessions.TryGetValue(sessionId, out var entry) ? entry.Tokens : null;
    }

    /// <inheritdoc />
    public void UpdateTokens(string sessionId, SpotifyTokenResponse tokens)
    {
        if (Sessions.TryGetValue(sessionId, out var entry))
        {
            entry.Tokens = tokens;
            entry.ExpiresAt = DateTime.UtcNow.AddSeconds(tokens.ExpiresIn);
        }
    }

    /// <inheritdoc />
    public void RemoveSession(string sessionId)
    {
        Sessions.TryRemove(sessionId, out _);
    }

    /// <inheritdoc />
    public bool SessionExists(string sessionId)
    {
        return Sessions.ContainsKey(sessionId);
    }

    /// <summary>
    /// Checks whether the access token for a given session is near expiry (within 60 seconds).
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <returns>True if the token is expired or near expiry.</returns>
    public bool IsTokenExpired(string sessionId)
    {
        if (!Sessions.TryGetValue(sessionId, out var entry))
        {
            return true;
        }

        return DateTime.UtcNow >= entry.ExpiresAt.AddSeconds(-60);
    }

    /// <summary>
    /// Internal record tracking tokens and their expiry for a session.
    /// </summary>
    private class SessionEntry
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
}
