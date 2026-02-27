using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Defines the contract for managing user sessions and their associated Spotify tokens.
/// </summary>
public interface ISessionManager
{
    /// <summary>
    /// Creates a new session and stores the provided tokens.
    /// </summary>
    /// <param name="tokens">The Spotify tokens to store.</param>
    /// <returns>The generated session ID.</returns>
    string CreateSession(SpotifyTokenResponse tokens);

    /// <summary>
    /// Retrieves the stored tokens for a given session ID.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <returns>The stored token response, or null if not found.</returns>
    SpotifyTokenResponse? GetTokens(string sessionId);

    /// <summary>
    /// Updates the stored tokens for an existing session (e.g., after a token refresh).
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="tokens">The updated token response.</param>
    void UpdateTokens(string sessionId, SpotifyTokenResponse tokens);

    /// <summary>
    /// Removes a session and its associated tokens.
    /// </summary>
    /// <param name="sessionId">The session identifier to remove.</param>
    void RemoveSession(string sessionId);

    /// <summary>
    /// Checks whether a session with the given ID exists.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <returns>True if the session exists, false otherwise.</returns>
    bool SessionExists(string sessionId);

    /// <summary>
    /// Checks whether the access token for a given session is expired or near expiry.
    /// </summary>
    /// <param name="sessionId">The session identifier.</param>
    /// <returns>True if the token is expired or near expiry.</returns>
    bool IsTokenExpired(string sessionId);
}
