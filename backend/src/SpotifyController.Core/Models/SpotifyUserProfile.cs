namespace SpotifyController.Core.Models;

/// <summary>
/// Represents a Spotify user's profile information.
/// </summary>
public class SpotifyUserProfile
{
    /// <summary>
    /// The user's display name on Spotify.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// The user's Spotify email address.
    /// </summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// URL to the user's profile image, or null if no image is set.
    /// </summary>
    public string? ImageUrl { get; set; }

    /// <summary>
    /// The user's Spotify user ID.
    /// </summary>
    public string SpotifyId { get; set; } = string.Empty;
}
