namespace SpotifyController.Core.Models;

/// <summary>
/// Request body for changing playback to a specific playlist.
/// </summary>
public class ChangePlaylistRequest
{
    /// <summary>
    /// The Spotify playlist ID to start playing.
    /// </summary>
    public string PlaylistId { get; set; } = string.Empty;
}
