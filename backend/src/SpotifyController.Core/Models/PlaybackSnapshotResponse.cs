namespace SpotifyController.Core.Models;

/// <summary>
/// Everything the client needs for one refresh, gathered from a single Spotify call.
/// <para>
/// Replaces the previous pattern of fetching state and current track separately — with a
/// third call to the artists endpoint on every poll — which cost roughly one Spotify
/// request per second and made a 429 inevitable rather than hypothetical.
/// </para>
/// </summary>
public class PlaybackSnapshotResponse
{
    /// <summary>
    /// The playback state, including device and volume, or null when nothing is playing.
    /// </summary>
    public PlaybackStateResponse? State { get; set; }

    /// <summary>
    /// The currently playing track, or null when nothing is playing or an ad is running.
    /// </summary>
    public CurrentTrackResponse? Track { get; set; }
}
