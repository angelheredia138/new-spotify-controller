using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// The phone's Bluetooth link: whether it's connected, and pairing a new phone (the Pi
/// advertises as "PC Hub" for a couple of minutes, then stops and hides again).
/// </summary>
public interface IPhonePairing
{
    /// <summary>How long the Pi advertises for a new phone.</summary>
    TimeSpan PairingWindow { get; }

    /// <summary>The link's state now. Ends pairing early once a new phone has paired.</summary>
    Task<PhoneLinkStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Starts advertising for a new phone, or extends a pairing already going.</summary>
    /// <exception cref="Exceptions.PhonePairingException">Bluetooth refused.</exception>
    Task<PhoneLinkStatus> StartPairingAsync(CancellationToken cancellationToken);

    /// <summary>Stops advertising and makes sure the Pi is no longer discoverable.</summary>
    Task<PhoneLinkStatus> StopPairingAsync(CancellationToken cancellationToken);
}
