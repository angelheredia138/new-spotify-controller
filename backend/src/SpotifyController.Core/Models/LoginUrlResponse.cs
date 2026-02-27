namespace SpotifyController.Core.Models;

/// <summary>
/// Response containing the Spotify authorization URL for the frontend to redirect to.
/// </summary>
public class LoginUrlResponse
{
    /// <summary>
    /// The full Spotify authorize URL the user should be redirected to.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// The OAuth state parameter used for CSRF protection.
    /// </summary>
    public string State { get; set; } = string.Empty;
}
