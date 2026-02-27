using System.Collections.Concurrent;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Session;

/// <summary>
/// In-memory session manager for a single-user application.
/// Stores Spotify tokens keyed by a generated session ID (GUID).
/// Automatically purges expired sessions every 10 minutes.
/// </summary>
public class InMemorySessionManager : ISessionManager, IDisposable
{
    private readonly ConcurrentDictionary<string, SessionEntry> Sessions = new();
    private readonly Timer _cleanupTimer;

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromMinutes(10);

    public InMemorySessionManager()
    {
        _cleanupTimer = new Timer(_ => CleanupExpiredSessions(), null, CleanupInterval, CleanupInterval);
    }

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
    /// Removes all sessions whose tokens have expired, preventing unbounded memory growth.
    /// </summary>
    public void CleanupExpiredSessions()
    {
        var now = DateTime.UtcNow;
        foreach (var key in Sessions.Keys)
        {
            if (Sessions.TryGetValue(key, out var entry) && now >= entry.ExpiresAt)
            {
                Sessions.TryRemove(key, out _);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _cleanupTimer.Dispose();
    }
}
