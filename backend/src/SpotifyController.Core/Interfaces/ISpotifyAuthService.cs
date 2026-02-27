using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Defines the contract for Spotify authentication operations.
/// </summary>
public interface ISpotifyAuthService
{
    /// <summary>
    /// Builds the Spotify authorization URL that the user should be redirected to.
    /// </summary>
    /// <returns>The authorization URL response.</returns>
    LoginUrlResponse GetLoginUrl();

    /// <summary>
    /// Exchanges an authorization code for Spotify access and refresh tokens.
    /// </summary>
    /// <param name="code">The authorization code from Spotify's OAuth redirect.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The token response containing access and refresh tokens.</returns>
    Task<SpotifyTokenResponse> ExchangeCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// Refreshes an expired access token using the stored refresh token.
    /// </summary>
    /// <param name="refreshToken">The refresh token to use.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new token response.</returns>
    Task<SpotifyTokenResponse> RefreshTokenAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves the current user's Spotify profile using the provided access token.
    /// </summary>
    /// <param name="accessToken">A valid Spotify access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The user's Spotify profile.</returns>
    Task<SpotifyUserProfile> GetCurrentUserAsync(string accessToken, CancellationToken cancellationToken);
}
