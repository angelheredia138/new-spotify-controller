using System.Threading.Channels;
using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// A live feed of the PC's state for the browser relay.
/// </summary>
public interface IPcStateStream
{
    /// <summary>
    /// Subscribes to state changes. The current state is delivered immediately.
    /// </summary>
    /// <returns>A subscription; dispose it to unsubscribe.</returns>
    IPcStateSubscription Subscribe();
}

/// <summary>
/// One subscriber's feed. Coalesces: a slow reader sees only the latest state.
/// </summary>
public interface IPcStateSubscription : IDisposable
{
    /// <summary>
    /// The state updates.
    /// </summary>
    ChannelReader<PcStateResponse> Updates { get; }
}
