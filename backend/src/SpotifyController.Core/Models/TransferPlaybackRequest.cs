namespace SpotifyController.Core.Models;

/// <summary>
/// Request to move playback to a specific Spotify Connect device.
/// </summary>
public class TransferPlaybackRequest
{
    /// <summary>
    /// The target device ID, as returned by <c>GET /api/playback/devices</c>.
    /// </summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>
    /// Whether playback should start on the target device. When false, the device becomes
    /// active but stays paused.
    /// </summary>
    public bool Play { get; set; } = true;
}
