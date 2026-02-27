namespace SpotifyController.Core.Models;

/// <summary>
/// Represents the token response received from Spotify's token endpoint.
/// </summary>
public class SpotifyTokenResponse
{
    /// <summary>
    /// The access token used to authenticate Spotify API requests.
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;

    /// <summary>
    /// The refresh token used to obtain a new access token when the current one expires.
    /// </summary>
    public string RefreshToken { get; set; } = string.Empty;

    /// <summary>
    /// The number of seconds until the access token expires.
    /// </summary>
    public int ExpiresIn { get; set; }

    /// <summary>
    /// The type of token (typically "Bearer").
    /// </summary>
    public string TokenType { get; set; } = string.Empty;
}
