using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DiscordAgent.Rpc;

/// <summary>
/// An event dispatched by Discord (<c>cmd: DISPATCH</c>).
/// </summary>
/// <param name="Name">The event name, such as <c>VOICE_SETTINGS_UPDATE</c>.</param>
/// <param name="Data">The event's <c>data</c> payload.</param>
public sealed record RpcEvent(string Name, JsonElement Data);

/// <summary>
/// One connection to the local Discord client over its IPC pipe.
/// <para>
/// Commands are correlated with their responses by <c>nonce</c>. Events are queued to
/// <see cref="Events"/> rather than handled on the read loop, because handling an event
/// often means sending a command — and a handler awaiting a response on the very loop
/// that reads responses would deadlock.
/// </para>
/// <para>
/// A connection is single-use. When <see cref="Completion"/> finishes, dispose it and open
/// a new one.
/// </para>
/// </summary>
public sealed class DiscordRpcClient : IAsyncDisposable
{
    /// <summary>
    /// How long an ordinary command may take. Measured commands complete in under 200 ms.
    /// </summary>
    public static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Serializer options for command arguments: Discord's wire names are snake_case.
    /// Nulls are written, because <c>channel_id: null</c> is how you leave a call.
    /// </summary>
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly Stream Pipe;
    private readonly ILogger Logger;
    private readonly SemaphoreSlim WriteLock = new(1, 1);
    private readonly ConcurrentDictionary<string, PendingCommand> Pending = new();
    private readonly Channel<RpcEvent> EventChannel = Channel.CreateUnbounded<RpcEvent>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource Lifetime = new();
    private long NonceCounter;
    private int Disposed;

    private DiscordRpcClient(Stream pipe, ILogger logger)
    {
        Pipe = pipe;
        Logger = logger;
    }

    /// <summary>
    /// Events dispatched by Discord, in arrival order. Completes when the connection ends.
    /// </summary>
    public ChannelReader<RpcEvent> Events => EventChannel.Reader;

    /// <summary>
    /// Completes when the connection ends, for any reason.
    /// </summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The close frame Discord sent, if the connection ended with one.
    /// </summary>
    public DiscordRpcException? CloseReason { get; private set; }

    /// <summary>
    /// The <c>user</c> object from the <c>READY</c> dispatch.
    /// </summary>
    public JsonElement ReadyUser { get; private set; }

    /// <summary>
    /// Performs the handshake on an open pipe and starts reading.
    /// </summary>
    /// <param name="pipe">An open Discord IPC pipe. Owned by the returned client.</param>
    /// <param name="clientId">The Discord application's client ID.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A connected client that has received <c>READY</c>.</returns>
    /// <exception cref="DiscordRpcException">Discord closed the connection, for example for an invalid client ID.</exception>
    public static async Task<DiscordRpcClient> ConnectAsync(
        Stream pipe,
        string clientId,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var client = new DiscordRpcClient(pipe, logger);
        try
        {
            await client.HandshakeAsync(clientId, cancellationToken);
            client.Completion = Task.Run(client.RunReadLoopAsync, CancellationToken.None);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Sends a command and waits for its response.
    /// </summary>
    /// <param name="command">The command name, such as <c>SET_VOICE_SETTINGS</c>.</param>
    /// <param name="args">The command arguments, serialized with snake_case names; null for none.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="evt">The event name, for <c>SUBSCRIBE</c> and <c>UNSUBSCRIBE</c>.</param>
    /// <param name="timeout">How long to wait; <see cref="DefaultCommandTimeout"/> if null.</param>
    /// <returns>The response's <c>data</c>.</returns>
    /// <exception cref="DiscordRpcException">Discord answered with an <c>ERROR</c> frame.</exception>
    /// <exception cref="DiscordRpcDisconnectedException">The connection closed before a response arrived.</exception>
    /// <exception cref="TimeoutException">No response arrived in time.</exception>
    public async Task<JsonElement> SendCommandAsync(
        string command,
        object? args,
        CancellationToken cancellationToken,
        string? evt = null,
        TimeSpan? timeout = null)
    {
        var nonce = Interlocked.Increment(ref NonceCounter).ToString(CultureInfo.InvariantCulture);
        var pending = new PendingCommand(command);
        Pending[nonce] = pending;

        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["cmd"] = command,
                ["args"] = args ?? new Dictionary<string, object?>(),
                ["nonce"] = nonce
            };

            if (evt != null)
            {
                payload["evt"] = evt;
            }

            await WriteFrameAsync(
                new RpcFrame(RpcOpcode.Frame, JsonSerializer.Serialize(payload, JsonOptions)),
                cancellationToken);

            return await pending.Completion.Task.WaitAsync(timeout ?? DefaultCommandTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"Discord did not answer {command} in time.");
        }
        finally
        {
            Pending.TryRemove(nonce, out _);
        }
    }

    /// <summary>
    /// Subscribes to an event, optionally scoped to a channel.
    /// </summary>
    /// <param name="evt">The event name.</param>
    /// <param name="channelId">The channel, for per-channel events; null for passive events.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord acknowledges the subscription.</returns>
    public Task SubscribeAsync(string evt, string? channelId, CancellationToken cancellationToken)
    {
        return SendCommandAsync(RpcCommands.Subscribe, ChannelArgs(channelId), cancellationToken, evt);
    }

    /// <summary>
    /// Unsubscribes from an event, optionally scoped to a channel.
    /// </summary>
    /// <param name="evt">The event name.</param>
    /// <param name="channelId">The channel, for per-channel events; null for passive events.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Discord acknowledges the unsubscription.</returns>
    public Task UnsubscribeAsync(string evt, string? channelId, CancellationToken cancellationToken)
    {
        return SendCommandAsync(RpcCommands.Unsubscribe, ChannelArgs(channelId), cancellationToken, evt);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref Disposed, 1) == 1)
        {
            return;
        }

        try
        {
            if (Completion.IsCompleted == false)
            {
                // Tell Discord we are leaving rather than letting the pipe simply vanish.
                await WriteFrameAsync(new RpcFrame(RpcOpcode.Close, "{}"), CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(1));
            }
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Could not send close frame to Discord");
        }

        Lifetime.Cancel();
        await Pipe.DisposeAsync();

        try
        {
            await Completion;
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Discord read loop ended with an error during dispose");
        }

        Lifetime.Dispose();
        WriteLock.Dispose();
    }

    private static object? ChannelArgs(string? channelId)
    {
        return channelId == null ? null : new { ChannelId = channelId };
    }

    /// <summary>
    /// Sends the handshake and waits for <c>READY</c>.
    /// </summary>
    private async Task HandshakeAsync(string clientId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(HandshakeTimeout);

        var handshake = JsonSerializer.Serialize(new { V = 1, ClientId = clientId }, JsonOptions);
        await WriteFrameAsync(new RpcFrame(RpcOpcode.Handshake, handshake), timeout.Token);

        while (true)
        {
            var frame = await RpcFrameCodec.ReadAsync(Pipe, timeout.Token)
                ?? throw new DiscordRpcDisconnectedException("Discord closed the pipe during the handshake.");

            switch (frame.Opcode)
            {
                case RpcOpcode.Ping:
                    await WriteFrameAsync(new RpcFrame(RpcOpcode.Pong, frame.Json), timeout.Token);
                    continue;

                case RpcOpcode.Close:
                    using (var closeDocument = JsonDocument.Parse(frame.Json))
                    {
                        throw DiscordRpcException.FromPayload(closeDocument.RootElement, command: null);
                    }

                case RpcOpcode.Frame:
                    using (var document = JsonDocument.Parse(frame.Json))
                    {
                        var root = document.RootElement;
                        if (GetString(root, "evt") == RpcEvents.Ready)
                        {
                            if (root.TryGetProperty("data", out var data)
                                && data.TryGetProperty("user", out var user))
                            {
                                ReadyUser = user.Clone();
                            }

                            return;
                        }
                    }

                    continue;

                default:
                    continue;
            }
        }
    }

    /// <summary>
    /// Reads frames until the connection ends, completing commands and queueing events.
    /// </summary>
    private async Task RunReadLoopAsync()
    {
        Exception? failure = null;
        try
        {
            while (!Lifetime.IsCancellationRequested)
            {
                var frame = await RpcFrameCodec.ReadAsync(Pipe, Lifetime.Token);
                if (frame == null)
                {
                    Logger.LogInformation("Discord closed the IPC pipe");
                    return;
                }

                switch (frame.Value.Opcode)
                {
                    case RpcOpcode.Ping:
                        await WriteFrameAsync(new RpcFrame(RpcOpcode.Pong, frame.Value.Json), Lifetime.Token);
                        break;

                    case RpcOpcode.Close:
                        using (var document = JsonDocument.Parse(frame.Value.Json))
                        {
                            CloseReason = DiscordRpcException.FromPayload(document.RootElement, command: null);
                        }

                        Logger.LogInformation(
                            "Discord closed the connection: {Code} {Message}",
                            CloseReason.Code,
                            CloseReason.RpcMessage);
                        return;

                    case RpcOpcode.Frame:
                        HandleMessage(frame.Value.Json);
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (Lifetime.IsCancellationRequested)
        {
            // Disposed.
        }
        catch (Exception ex)
        {
            failure = ex;
            if (Disposed == 0)
            {
                Logger.LogInformation("Discord IPC connection lost: {Reason}", ex.Message);
            }
        }
        finally
        {
            EventChannel.Writer.TryComplete();

            var disconnected = new DiscordRpcDisconnectedException("The connection to Discord closed.", failure);
            foreach (var pending in Pending.Values)
            {
                pending.Completion.TrySetException(disconnected);
            }
        }
    }

    /// <summary>
    /// Routes a frame to the command awaiting it, or to the event queue.
    /// </summary>
    private void HandleMessage(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var nonce = GetString(root, "nonce");
        var evt = GetString(root, "evt");
        var data = root.TryGetProperty("data", out var dataElement) ? dataElement.Clone() : default;

        if (nonce != null && Pending.TryGetValue(nonce, out var pending))
        {
            if (evt == RpcEvents.Error)
            {
                pending.Completion.TrySetException(DiscordRpcException.FromPayload(data, pending.Command));
            }
            else
            {
                pending.Completion.TrySetResult(data);
            }

            return;
        }

        if (GetString(root, "cmd") == RpcCommands.Dispatch && evt != null)
        {
            EventChannel.Writer.TryWrite(new RpcEvent(evt, data));
        }
    }

    /// <summary>
    /// Writes one frame. Serialized, because two concurrent writes could interleave
    /// their bytes on the pipe.
    /// </summary>
    private async Task WriteFrameAsync(RpcFrame frame, CancellationToken cancellationToken)
    {
        var bytes = RpcFrameCodec.Encode(frame);
        await WriteLock.WaitAsync(cancellationToken);
        try
        {
            await Pipe.WriteAsync(bytes, cancellationToken);
            await Pipe.FlushAsync(cancellationToken);
        }
        finally
        {
            WriteLock.Release();
        }
    }

    private static string? GetString(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object
               && element.TryGetProperty(property, out var value)
               && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    /// <summary>
    /// A command awaiting its response.
    /// </summary>
    private sealed class PendingCommand
    {
        public PendingCommand(string command)
        {
            Command = command;
        }

        public string Command { get; }

        public TaskCompletionSource<JsonElement> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
