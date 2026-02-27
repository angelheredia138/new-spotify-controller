namespace SpotifyController.Core.Models;

/// <summary>
/// Represents the full playback state returned by Spotify's /me/player endpoint.
/// </summary>
public class PlaybackStateResponse
{
    /// <summary>
    /// Whether playback is currently active.
    /// </summary>
    public bool IsPlaying { get; set; }

    /// <summary>
    /// Whether shuffle mode is enabled.
    /// </summary>
    public bool ShuffleState { get; set; }

    /// <summary>
    /// The current repeat mode.
    /// </summary>
    public string RepeatState { get; set; } = string.Empty;

    /// <summary>
    /// The current playback progress in milliseconds.
    /// </summary>
    public int ProgressMs { get; set; }

    /// <summary>
    /// The total duration of the current track in milliseconds.
    /// </summary>
    public int DurationMs { get; set; }

    /// <summary>
    /// The currently active device, if any.
    /// </summary>
    public DeviceResponse? Device { get; set; }

    /// <summary>
    /// The Spotify context URI or null if none.
    /// </summary>
    public string? ContextUri { get; set; }
}
