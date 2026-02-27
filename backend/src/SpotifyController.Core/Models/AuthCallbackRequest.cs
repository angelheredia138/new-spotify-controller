namespace SpotifyController.Core.Models;

/// <summary>
/// Request body sent from the frontend when exchanging an authorization code for tokens.
/// </summary>
public class AuthCallbackRequest
{
    /// <summary>
    /// The authorization code received from Spotify's OAuth redirect.
    /// </summary>
    public string Code { get; set; } = string.Empty;
}
