namespace SpotifyController.Core.Models;

/// <summary>
/// Represents the list of a user's Spotify playlists.
/// </summary>
public class PlaylistListResponse
{
    /// <summary>
    /// The list of playlists.
    /// </summary>
    public List<PlaylistSummary> Playlists { get; set; } = new();
}
