namespace SpotifyController.Core.Models;

/// <summary>
/// The phone's Bluetooth link, for the settings screen.
/// </summary>
public sealed record PhoneLinkStatus
{
    /// <summary>Whether Bluetooth can be asked at all (false off the Pi).</summary>
    public bool IsAvailable { get; init; }

    /// <summary>The connected phone's name, or null when none is connected.</summary>
    public string? ConnectedDevice { get; init; }

    /// <summary>How many devices are paired with the Pi.</summary>
    public int PairedCount { get; init; }

    /// <summary>While pairing a new phone: when advertising stops. Null otherwise.</summary>
    public DateTimeOffset? PairingUntil { get; init; }

    /// <summary>The phone that paired during the last pairing window, if one did.</summary>
    public string? JustPaired { get; init; }
}
