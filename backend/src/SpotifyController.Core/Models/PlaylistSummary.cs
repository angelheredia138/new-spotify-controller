namespace SpotifyController.Core.Models;

/// <summary>
/// Represents a summary of a user's Spotify playlist.
/// </summary>
public class PlaylistSummary
{
    /// <summary>
    /// The Spotify playlist ID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The playlist name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// URL to the playlist cover image, or null if none.
    /// </summary>
    public string? ImageUrl { get; set; }
}
