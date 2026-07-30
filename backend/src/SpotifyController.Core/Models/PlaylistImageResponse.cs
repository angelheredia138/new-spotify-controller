namespace SpotifyController.Core.Models;

/// <summary>
/// Response carrying a playlist's cover image URL.
/// </summary>
public class PlaylistImageResponse
{
    /// <summary>
    /// The cover image URL.
    /// </summary>
    public string ImageUrl { get; set; } = string.Empty;
}
