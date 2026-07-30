using SpotifyController.Core.Models;
using SpotifyController.Core.Exceptions;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Defines the contract for Spotify authentication operations.
/// </summary>
public interface ISpotifyAuthService
{
    /// <summary>
    /// Builds the Spotify authorization URL and the OAuth state that must accompany it.
    /// </summary>
    /// <returns>The authorize URL and its state parameter.</returns>
    LoginChallenge CreateLoginChallenge();

    /// <summary>
    /// Exchanges an authorization code for Spotify access and refresh tokens.
    /// </summary>
    /// <param name="code">The authorization code from Spotify's OAuth redirect.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The token response containing access and refresh tokens.</returns>
    /// <exception cref="SpotifyAuthException">Spotify rejected the code exchange.</exception>
    Task<SpotifyTokenResponse> ExchangeCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// Refreshes an expired access token using the stored refresh token.
    /// </summary>
    /// <param name="refreshToken">The refresh token to use.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new token response.</returns>
    /// <exception cref="SpotifyAuthException">
    /// Spotify rejected the request. Callers must inspect
    /// <see cref="SpotifyAuthException.IsGrantRejected"/> before destroying a session:
    /// only a rejected grant is permanent, and everything else is transient.
    /// </exception>
    Task<SpotifyTokenResponse> RefreshTokenAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves the current user's Spotify profile using the provided access token.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The user's Spotify profile.</returns>
    /// <exception cref="SpotifyApiException">Spotify returned a non-success status.</exception>
    Task<SpotifyUserProfile> GetCurrentUserAsync(string accessToken, CancellationToken cancellationToken);
}
