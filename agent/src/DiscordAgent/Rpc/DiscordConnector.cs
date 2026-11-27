using DiscordAgent.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DiscordAgent.Rpc;

/// <summary>
/// Opens an authenticated-ready connection to the local Discord client: find the pipe,
/// open it, and perform the handshake.
/// </summary>
public class DiscordConnector
{
    private readonly DiscordPipeLocator PipeLocator;
    private readonly DiscordAppOptions Options;
    private readonly ILoggerFactory LoggerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordConnector"/> class.
    /// </summary>
    /// <param name="pipeLocator">The pipe locator.</param>
    /// <param name="options">The Discord application options.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    public DiscordConnector(
        DiscordPipeLocator pipeLocator,
        IOptions<DiscordAppOptions> options,
        ILoggerFactory loggerFactory)
    {
        PipeLocator = pipeLocator;
        Options = options.Value;
        LoggerFactory = loggerFactory;
    }

    /// <summary>
    /// Connects and completes the handshake.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A connected client.</returns>
    /// <exception cref="DiscordNotRunningException">No Discord pipe could be opened.</exception>
    /// <exception cref="DiscordRpcException">Discord rejected the handshake.</exception>
    public virtual async Task<DiscordRpcClient> ConnectAsync(CancellationToken cancellationToken)
    {
        var pipe = await PipeLocator.OpenAsync(cancellationToken)
            ?? throw new DiscordNotRunningException();

        return await DiscordRpcClient.ConnectAsync(
            pipe,
            Options.ClientId,
            LoggerFactory.CreateLogger<DiscordRpcClient>(),
            cancellationToken);
    }
}

/// <summary>
/// Thrown when no Discord IPC pipe can be opened — Discord is not running in this
/// Windows session.
/// </summary>
public class DiscordNotRunningException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordNotRunningException"/> class.
    /// </summary>
    public DiscordNotRunningException()
        : base("Discord is not running on this PC.")
    {
    }
}
