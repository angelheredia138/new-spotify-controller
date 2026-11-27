using System.Net.WebSockets;

namespace SpotifyController.Core.Interfaces;

/// <summary>
/// Accepts the agent's inbound connection.
/// </summary>
public interface IDiscordAgentLink
{
    /// <summary>
    /// Runs the link over an accepted, already-authenticated WebSocket until it closes.
    /// A new connection replaces any existing one.
    /// </summary>
    /// <param name="socket">The agent's WebSocket.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the link ends.</returns>
    Task RunAsync(WebSocket socket, CancellationToken cancellationToken);
}
