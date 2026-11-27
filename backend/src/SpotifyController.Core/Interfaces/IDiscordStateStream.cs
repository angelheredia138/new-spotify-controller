using System.Threading.Channels;
using SpotifyController.Core.Models;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// A live feed of Discord state for the browser relay.
/// </summary>
public interface IDiscordStateStream
{
    /// <summary>
    /// Subscribes to state changes. The current state is delivered immediately.
    /// </summary>
    /// <returns>A subscription; dispose it to unsubscribe.</returns>
    IDiscordStateSubscription Subscribe();
}

/// <summary>
/// One subscriber's feed. Coalesces: a slow reader sees only the latest state, never a
/// backlog of superseded ones.
/// </summary>
public interface IDiscordStateSubscription : IDisposable
{
    /// <summary>
    /// The state updates.
    /// </summary>
    ChannelReader<DiscordStateResponse> Updates { get; }
}
