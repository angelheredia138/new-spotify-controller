namespace SpotifyController.Core.Models;

/// <summary>
/// Represents the currently playing track with metadata.
/// </summary>
public class CurrentTrackResponse
{
    /// <summary>
    /// The track title.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// The primary artist name.
    /// </summary>
    public string Artist { get; set; } = string.Empty;

    /// <summary>
    /// URL to the album cover image.
    /// </summary>
    public string? AlbumImageUrl { get; set; }

    /// <summary>
    /// URL to the artist profile image (fetched via secondary API call).
    /// </summary>
    public string? ArtistImageUrl { get; set; }

    /// <summary>
    /// The current playback progress in milliseconds.
    /// </summary>
    public int ProgressMs { get; set; }

    /// <summary>
    /// The total track duration in milliseconds.
    /// </summary>
    public int DurationMs { get; set; }

    /// <summary>
    /// The Spotify track ID.
    /// </summary>
    public string TrackId { get; set; } = string.Empty;
}
