namespace SpotifyController.Core.Models;

/// <summary>
/// Represents a Spotify Connect device.
/// </summary>
public class DeviceResponse
{
    /// <summary>
    /// The device ID. May be null for privacy reasons.
    /// </summary>
    public string? Id { get; set; }

    /// <summary>
    /// The name of the device.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The device type.
    /// </summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>
    /// Whether this device is the currently active device.
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// The current volume percentage (0–100).
    /// </summary>
    public int VolumePercent { get; set; }
}
