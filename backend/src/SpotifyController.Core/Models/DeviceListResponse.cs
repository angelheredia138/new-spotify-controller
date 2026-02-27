namespace SpotifyController.Core.Models;

/// <summary>
/// Represents the list of available Spotify Connect devices.
/// </summary>
public class DeviceListResponse
{
    /// <summary>
    /// The list of available devices.
    /// </summary>
    public List<DeviceResponse> Devices { get; set; } = new();
}
