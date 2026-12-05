using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using DiscordAgent.Configuration;
using DiscordAgent.Models;
using DiscordAgent.State;
using Microsoft.Extensions.Options;

namespace DiscordAgent.Transport;

/// <summary>
/// Routes the tracker's events to the current Pi link, if there is one. While the link
/// is down, events are dropped — the snapshot sent on reconnect supersedes them.
/// </summary>
public sealed class AgentEventBus : IAgentEventSink
{
    private Channel<AgentMessage>? Current;

    /// <inheritdoc />
    public void Publish(AgentMessage message)
    {
        Volatile.Read(ref Current)?.Writer.TryWrite(message);
    }

    /// <summary>
    /// Starts routing events into a new outbound queue, replacing any previous one.
    /// </summary>
    /// <returns>The queue. Command responses are written to it too, so one loop owns the socket's send side.</returns>
    public Channel<AgentMessage> Attach()
    {
        var channel = Channel.CreateUnbounded<AgentMessage>(new UnboundedChannelOptions { SingleReader = true });
        Interlocked.Exchange(ref Current, channel)?.Writer.TryComplete();
        return channel;
    }

    /// <summary>
    /// Stops routing into <paramref name="channel"/>.
    /// </summary>
    /// <param name="channel">The queue returned by <see cref="Attach"/>.</param>
    public void Detach(Channel<AgentMessage> channel)
    {
        Interlocked.CompareExchange(ref Current, null, channel);
        channel.Writer.TryComplete();
    }
}

/// <summary>
/// Dials out to the Pi and keeps the link up: send a snapshot, stream events, execute
/// commands, and reconnect with backoff whenever the link drops.
/// <para>
/// The agent connects out rather than listening, so the PC exposes no port at all. It
/// also means every reconnect lives here, next to the Discord reconnect logic.
/// </para>
/// </summary>
public class PiLink : BackgroundService
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HealthyLink = TimeSpan.FromMinutes(1);
    private const int MaxMessageBytes = 1024 * 1024;

    private readonly AgentEventBus Bus;
    private readonly AgentSnapshot Snapshot;
    private readonly AgentCommandHandler Handler;
    private readonly PiLinkOptions Options;
    private readonly TimeProvider Clock;
    private readonly ILogger<PiLink> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PiLink"/> class.
    /// </summary>
    /// <param name="bus">The event bus.</param>
    /// <param name="snapshot">The whole agent's state, sent first on every link.</param>
    /// <param name="handler">The command handler.</param>
    /// <param name="options">The link options.</param>
    /// <param name="clock">The time provider.</param>
    /// <param name="logger">The logger instance.</param>
    public PiLink(
        AgentEventBus bus,
        AgentSnapshot snapshot,
        AgentCommandHandler handler,
        IOptions<PiLinkOptions> options,
        TimeProvider clock,
        ILogger<PiLink> logger)
    {
        Bus = bus;
        Snapshot = snapshot;
        Handler = handler;
        Options = options.Value;
        Clock = clock;
        Logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var backoff = new Backoff(Options.ReconnectInitialDelay, Options.ReconnectMaxDelay, jitterFraction: 0.25);
        var uri = new Uri(Options.Url);
        var pin = CertificatePin.Parse(Options.CertificateSha256);
        string? lastFailure = null;

        if (uri.Scheme == Uri.UriSchemeWs)
        {
            Logger.LogWarning("The Pi link is unencrypted (ws://); the agent token crosses the LAN in the clear");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            DateTimeOffset? connectedAt = null;
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.SetRequestHeader("Authorization", "Bearer " + Options.AgentToken);
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);

                if (pin != null)
                {
                    // Accept the Pi's own certificate and nothing else.
                    socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                        CertificatePin.Matches(certificate, pin);
                }

                using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                {
                    connectTimeout.CancelAfter(ConnectTimeout);
                    await socket.ConnectAsync(uri, connectTimeout.Token);
                }

                connectedAt = Clock.GetUtcNow();
                lastFailure = null;
                Logger.LogInformation("Connected to the Pi at {Url}", uri);

                await RunLinkAsync(socket, stoppingToken);
                Logger.LogInformation("Pi link closed");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Log a failure once, not on every retry: a Pi that is off for the night
                // should cost one line, not one every 30 seconds.
                var reason = Describe(ex);
                if (reason != lastFailure)
                {
                    Logger.LogWarning("Pi link unavailable ({Reason}); retrying with backoff", reason);
                    lastFailure = reason;
                }
            }

            if (connectedAt != null && Clock.GetUtcNow() - connectedAt >= HealthyLink)
            {
                backoff.Reset();
            }

            try
            {
                await Task.Delay(backoff.Next(), Clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Runs one link: snapshot first, then events and command responses, until either
    /// side ends.
    /// </summary>
    private async Task RunLinkAsync(ClientWebSocket socket, CancellationToken stoppingToken)
    {
        // Attach before snapshotting. Events published in between are queued behind the
        // snapshot with a seq at or below it, and the Pi discards them as already seen.
        var channel = Bus.Attach();
        using var linkCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

        try
        {
            await SendAsync(socket, Snapshot.Take(), linkCancellation.Token);

            var sendLoop = SendLoopAsync(socket, channel.Reader, linkCancellation.Token);
            var receiveLoop = ReceiveLoopAsync(socket, channel.Writer, linkCancellation.Token);

            var finished = await Task.WhenAny(sendLoop, receiveLoop);
            linkCancellation.Cancel();

            try
            {
                await Task.WhenAll(sendLoop, receiveLoop);
            }
            catch (OperationCanceledException) when (linkCancellation.IsCancellationRequested)
            {
            }
            catch (WebSocketException) when (finished.IsCompletedSuccessfully)
            {
                // The other loop was aborted by the cancellation; the first one's result stands.
            }

            await finished;
        }
        finally
        {
            Bus.Detach(channel);
            await TryCloseAsync(socket);
        }
    }

    private async Task SendLoopAsync(ClientWebSocket socket, ChannelReader<AgentMessage> reader, CancellationToken cancellationToken)
    {
        await foreach (var message in reader.ReadAllAsync(cancellationToken))
        {
            await SendAsync(socket, message, cancellationToken);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, ChannelWriter<AgentMessage> writer, CancellationToken cancellationToken)
    {
        while (true)
        {
            string? text;
            using (var receiveTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                receiveTimeout.CancelAfter(Options.ReceiveTimeout);
                try
                {
                    text = await ReceiveTextAsync(socket, receiveTimeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // The Pi pings every 15 s; silence this long means it, or the LAN, is gone.
                    throw new TimeoutException($"Nothing received from the Pi for {Options.ReceiveTimeout.TotalSeconds:0} s.");
                }
            }

            if (text == null)
            {
                return;
            }

            AgentCommand? command;
            try
            {
                command = JsonSerializer.Deserialize<AgentCommand>(text, AgentProtocol.JsonOptions);
            }
            catch (JsonException ex)
            {
                Logger.LogWarning("Ignoring malformed command from the Pi: {Message}", ex.Message);
                continue;
            }

            if (command == null || string.IsNullOrEmpty(command.Id) || string.IsNullOrEmpty(command.Cmd))
            {
                Logger.LogWarning("Ignoring command from the Pi with no id or cmd");
                continue;
            }

            // Run concurrently: a slow Discord call must not hold up the pings behind it.
            _ = HandleCommandAsync(command, writer, cancellationToken);
        }
    }

    private async Task HandleCommandAsync(AgentCommand command, ChannelWriter<AgentMessage> writer, CancellationToken cancellationToken)
    {
        ResponseMessage response;
        try
        {
            if (command.Cmd != AgentCommandNames.Ping)
            {
                // The mixer asks for the app list every few seconds while it's open, and a
                // volume drag sends a stream of commands: keep those out of the daily log.
                var level = command.Cmd is AgentCommandNames.AudioGetSessions
                    or AgentCommandNames.AudioSetVolume
                    or AgentCommandNames.AudioSetSessionVolume
                    ? LogLevel.Debug
                    : LogLevel.Information;
                Logger.Log(level, "Command from the Pi: {Command}", command.Cmd);
            }

            response = await Handler.HandleAsync(command, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Command {Command} failed unexpectedly", command.Cmd);
            response = new ResponseMessage(command.Id, false, new AgentError(AgentErrorCodes.Internal, "The agent failed to run the command."));
        }

        writer.TryWrite(response);
    }

    private static async Task SendAsync(ClientWebSocket socket, AgentMessage message, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), AgentProtocol.JsonOptions);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
    }

    /// <summary>
    /// Reads one complete text message.
    /// </summary>
    /// <returns>The message, or null if the Pi closed the link.</returns>
    private static async Task<string?> ReceiveTextAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, result.Count);
            if (message.Length > MaxMessageBytes)
            {
                throw new InvalidDataException("Message from the Pi exceeded the size limit.");
            }

            if (result.EndOfMessage)
            {
                return System.Text.Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            }
        }
    }

    private async Task TryCloseAsync(ClientWebSocket socket)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "agent closing", timeout.Token);
        }
        catch (Exception ex)
        {
            Logger.LogDebug(ex, "Could not close the Pi link cleanly");
        }
    }

    private static string Describe(Exception exception)
    {
        return exception switch
        {
            WebSocketException { InnerException: HttpRequestException { InnerException: System.Security.Authentication.AuthenticationException } } =>
                "the Pi presented a certificate that does not match Pi:CertificateSha256",
            WebSocketException { InnerException: HttpRequestException http } => http.Message,
            WebSocketException ws when ws.Message.Contains("'401'", StringComparison.Ordinal) =>
                "the Pi rejected the agent token — check Pi:AgentToken matches DiscordAgent:AgentToken",
            _ => exception.Message
        };
    }
}
