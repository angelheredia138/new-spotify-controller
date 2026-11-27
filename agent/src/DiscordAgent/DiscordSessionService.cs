using DiscordAgent.Auth;
using DiscordAgent.Configuration;
using DiscordAgent.Models;
using DiscordAgent.Rpc;
using DiscordAgent.State;
using DiscordAgent.Transport;
using Microsoft.Extensions.Options;

namespace DiscordAgent;

/// <summary>
/// Owns the connection to the local Discord client for the life of the agent: connect,
/// authenticate, subscribe, track state, and reconnect — forever.
/// <para>
/// Nothing here may end the loop except shutdown. Discord closing, restarting, updating,
/// rejecting the token or sending an unexpected payload are all ordinary states of the
/// world, reported to the Pi through <see cref="CallStateTracker"/>.
/// </para>
/// </summary>
public class DiscordSessionService : BackgroundService
{
    /// <summary>How often to check for the pipe while Discord is closed. Listing pipes is free.</summary>
    private static readonly TimeSpan PipePollInterval = TimeSpan.FromSeconds(5);

    /// <summary>How often to check whether <c>--authorize</c> has written a new grant.</summary>
    private static readonly TimeSpan TokenPollInterval = TimeSpan.FromSeconds(10);

    /// <summary>A connection that lasted this long resets the reconnect spacing to the floor.</summary>
    private static readonly TimeSpan HealthyConnection = TimeSpan.FromMinutes(2);

    /// <summary>How often to check whether the grant needs refreshing.</summary>
    private static readonly TimeSpan RefreshCheckInterval = TimeSpan.FromHours(1);

    /// <summary>How often to check whether a ring has timed out.</summary>
    private static readonly TimeSpan RingCheckInterval = TimeSpan.FromSeconds(2);

    private readonly DiscordPipeLocator PipeLocator;
    private readonly DiscordConnector Connector;
    private readonly DiscordAuthenticator Authenticator;
    private readonly TokenStore Store;
    private readonly CallStateTracker Tracker;
    private readonly DiscordAppOptions Options;
    private readonly TimeProvider Clock;
    private readonly ILogger<DiscordSessionService> Logger;
    private readonly RpcReconnectPolicy ReconnectPolicy = new();
    private readonly SemaphoreSlim WatchLock = new(1, 1);

    private volatile DiscordRpcClient? ReadyClientValue;
    private string? WatchedChannelId;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordSessionService"/> class.
    /// </summary>
    /// <param name="pipeLocator">The pipe locator.</param>
    /// <param name="connector">The connector.</param>
    /// <param name="authenticator">The authenticator.</param>
    /// <param name="store">The token store.</param>
    /// <param name="tracker">The state tracker.</param>
    /// <param name="options">The Discord application options.</param>
    /// <param name="clock">The time provider.</param>
    /// <param name="logger">The logger instance.</param>
    public DiscordSessionService(
        DiscordPipeLocator pipeLocator,
        DiscordConnector connector,
        DiscordAuthenticator authenticator,
        TokenStore store,
        CallStateTracker tracker,
        IOptions<DiscordAppOptions> options,
        TimeProvider clock,
        ILogger<DiscordSessionService> logger)
    {
        PipeLocator = pipeLocator;
        Connector = connector;
        Authenticator = authenticator;
        Store = store;
        Tracker = tracker;
        Options = options.Value;
        Clock = clock;
        Logger = logger;
    }

    /// <summary>
    /// The connected, authenticated client, or null when Discord is not ready.
    /// </summary>
    public DiscordRpcClient? ReadyClient => ReadyClientValue;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!PipeLocator.AnyPipeExists())
                {
                    if (Tracker.DiscordState != DiscordClientStates.NotRunning)
                    {
                        Logger.LogInformation("Discord is not running; waiting for it to start");
                        Tracker.SetStatus(DiscordClientStates.NotRunning, null);
                    }

                    await Task.Delay(PipePollInterval, Clock, stoppingToken);
                    continue;
                }

                var delay = ReconnectPolicy.GetDelay(Clock.GetUtcNow());
                if (delay > TimeSpan.Zero)
                {
                    Logger.LogInformation(
                        "Waiting {Delay:mm\\:ss} before connecting to Discord (it allows 2 connections per minute)",
                        delay);
                    await Task.Delay(delay, Clock, stoppingToken);
                    continue;
                }

                ReconnectPolicy.RecordAttempt(Clock.GetUtcNow());
                var waitForGrant = await RunConnectionAsync(stoppingToken);
                if (waitForGrant)
                {
                    await WaitForNewGrantAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Belt and braces: the loop must survive anything.
                Logger.LogError(ex, "Unexpected failure in the Discord session loop");
                ReconnectPolicy.RecordFailure();
                await Task.Delay(PipePollInterval, Clock, stoppingToken);
            }
        }
    }

    /// <summary>
    /// Runs one connection from handshake to disconnect.
    /// </summary>
    /// <returns>True if the grant is unusable and the loop should wait for <c>--authorize</c>.</returns>
    private async Task<bool> RunConnectionAsync(CancellationToken stoppingToken)
    {
        var startedAt = Clock.GetUtcNow();
        var healthy = false;
        string? terminalState = null;
        DiscordRpcClient? client = null;

        Tracker.SetStatus(DiscordClientStates.Connecting, null);

        try
        {
            client = await Connector.ConnectAsync(stoppingToken);

            var auth = await Authenticator.AuthenticateAsync(client, stoppingToken);
            if (auth.Outcome != AuthOutcome.Authenticated)
            {
                terminalState = auth.Outcome == AuthOutcome.ScopeRevoked
                    ? DiscordClientStates.ScopeRevoked
                    : DiscordClientStates.NeedsAuthorization;
                return true;
            }

            var user = RpcPayloads.ParseUser(auth.User);
            Tracker.SetStatus(DiscordClientStates.Connecting, user);

            await InitializeAsync(client, stoppingToken);

            ReadyClientValue = client;
            Tracker.SetStatus(DiscordClientStates.Ready, user);
            Logger.LogInformation("Connected to Discord as {User}", user?.Username);

            await PumpEventsAsync(client, stoppingToken);

            healthy = Clock.GetUtcNow() - startedAt >= HealthyConnection;
            Logger.LogInformation("Discord connection ended after {Duration:hh\\:mm\\:ss}", Clock.GetUtcNow() - startedAt);
            return false;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (DiscordNotRunningException)
        {
            Logger.LogInformation("Discord pipe could not be opened");
            return false;
        }
        catch (DiscordRpcException ex)
        {
            Logger.LogWarning("Discord rejected the connection: {Message}", ex.Message);
            return false;
        }
        catch (Exception ex) when (ex is DiscordRpcDisconnectedException or IOException or TimeoutException or HttpRequestException)
        {
            Logger.LogWarning("Discord connection failed: {Message}", ex.Message);
            return false;
        }
        finally
        {
            ReadyClientValue = null;
            WatchedChannelId = null;

            if (client != null)
            {
                await client.DisposeAsync();
            }

            Tracker.ResetForDisconnect(terminalState
                ?? (PipeLocator.AnyPipeExists() ? DiscordClientStates.Connecting : DiscordClientStates.NotRunning));

            if (healthy)
            {
                ReconnectPolicy.RecordSuccess();
            }
            else
            {
                ReconnectPolicy.RecordFailure();
            }
        }
    }

    /// <summary>
    /// Subscribes to the passive events and reads the initial state.
    /// </summary>
    private async Task InitializeAsync(DiscordRpcClient client, CancellationToken cancellationToken)
    {
        foreach (var evt in RpcEvents.Passive)
        {
            try
            {
                await client.SubscribeAsync(evt, null, cancellationToken);
            }
            catch (DiscordRpcException ex)
            {
                Logger.LogWarning("Discord refused subscription to {Event}: {Message}", evt, ex.Message);
            }
        }

        Tracker.SetVoiceSettings(RpcPayloads.ParseVoiceSettings(
            await client.SendCommandAsync(RpcCommands.GetVoiceSettings, null, cancellationToken)));

        // Subscribe to the call before reading its participants, so nobody joining in
        // between is missed.
        var selected = RpcPayloads.ParseSelectedChannel(
            await client.SendCommandAsync(RpcCommands.GetSelectedVoiceChannel, null, cancellationToken));

        if (selected != null)
        {
            await WatchChannelAsync(client, selected.ChannelId, cancellationToken);
            selected = RpcPayloads.ParseSelectedChannel(
                await client.SendCommandAsync(RpcCommands.GetSelectedVoiceChannel, null, cancellationToken));
        }

        Tracker.SetCall(selected);
    }

    /// <summary>
    /// Handles events until the connection ends, with housekeeping running alongside.
    /// </summary>
    private async Task PumpEventsAsync(DiscordRpcClient client, CancellationToken stoppingToken)
    {
        using var sessionCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var housekeeping = RunHousekeepingAsync(client, sessionCancellation.Token);

        try
        {
            await foreach (var evt in client.Events.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await HandleEventAsync(client, evt, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // One bad event must not end the session.
                    Logger.LogWarning(ex, "Failed to handle Discord event {Event}", evt.Name);
                }
            }
        }
        finally
        {
            sessionCancellation.Cancel();
            try
            {
                await housekeeping;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    /// <summary>
    /// Expires rings Discord never resolves, and keeps the grant fresh on a long-lived
    /// connection.
    /// </summary>
    private async Task RunHousekeepingAsync(DiscordRpcClient client, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(RingCheckInterval, Clock);
        var nextRefreshCheck = Clock.GetUtcNow() + RefreshCheckInterval;

        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            try
            {
                var expired = Tracker.ExpireIncomingCall(Clock.GetUtcNow(), Options.IncomingCallTimeout);
                if (expired != null)
                {
                    Logger.LogInformation("Incoming call on {Channel} expired unanswered", expired);
                    if (Tracker.CurrentChannelId == null)
                    {
                        await WatchChannelAsync(client, null, cancellationToken);
                    }
                }

                if (Clock.GetUtcNow() >= nextRefreshCheck)
                {
                    nextRefreshCheck = Clock.GetUtcNow() + RefreshCheckInterval;
                    var terminal = await Authenticator.EnsureFreshAsync(cancellationToken);
                    if (terminal != null)
                    {
                        // The live connection stays authenticated; the next one will not.
                        Logger.LogWarning("Discord grant can no longer be refreshed ({Outcome}); re-authorization will be needed", terminal);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Discord housekeeping failed");
            }
        }
    }

    /// <summary>
    /// Applies one Discord event to the tracker.
    /// </summary>
    private async Task HandleEventAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        switch (evt.Name)
        {
            case RpcEvents.NotificationCreate:
                await HandleNotificationAsync(client, evt, cancellationToken);
                break;

            case RpcEvents.VoiceChannelSelect:
                await HandleChannelSelectAsync(client, evt, cancellationToken);
                break;

            case RpcEvents.VoiceConnectionStatus:
                if (Tracker.SetConnectionState(RpcPayloads.GetString(evt.Data, "state")))
                {
                    Logger.LogDebug("Voice connection state: {State}", RpcPayloads.GetString(evt.Data, "state"));
                }

                break;

            case RpcEvents.VoiceSettingsUpdate:
                if (RpcPayloads.ParseVoiceSettings(evt.Data) is { } settings)
                {
                    Tracker.SetVoiceSettings(settings);
                }

                break;

            case RpcEvents.VoiceStateCreate:
            case RpcEvents.VoiceStateUpdate:
                if (IsWatchingCurrentCall() && RpcPayloads.ParseVoiceState(evt.Data) is { } state)
                {
                    Tracker.UpsertParticipant(state);
                }
                else
                {
                    Logger.LogInformation("{Event} while not in a call (ringing channel {Channel})", evt.Name, WatchedChannelId);
                }

                break;

            case RpcEvents.VoiceStateDelete:
                await HandleVoiceStateDeleteAsync(client, evt, cancellationToken);
                break;

            case RpcEvents.SpeakingStart:
            case RpcEvents.SpeakingStop:
                if (RpcPayloads.ParseUserId(evt.Data) is { } speakerId)
                {
                    Tracker.SetSpeaking(speakerId, evt.Name == RpcEvents.SpeakingStart);
                }

                break;
        }
    }

    private async Task HandleNotificationAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        var call = RpcPayloads.TryParseIncomingCall(evt.Data, Tracker.SelfUserId, Clock.GetUtcNow());
        if (call == null)
        {
            return;
        }

        Logger.LogInformation("Incoming call from {Caller} on {Channel}", call.From.Username, call.ChannelId);
        if (!Tracker.RaiseIncomingCall(call) || Tracker.CurrentChannelId != null)
        {
            // Already in a call: the per-channel slot belongs to it, and a ring can only
            // expire by timeout.
            return;
        }

        // Watch the ringing channel so the caller hanging up can end the ring.
        var accepted = await WatchChannelAsync(client, call.ChannelId, cancellationToken);
        Logger.LogInformation(
            accepted
                ? "Watching ringing channel {Channel} for the caller leaving"
                : "Ringing channel {Channel} refused subscriptions; the ring will expire by timeout",
            call.ChannelId);
    }

    private async Task HandleChannelSelectAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        var channelId = RpcPayloads.GetString(evt.Data, "channel_id");
        Logger.LogInformation("Voice channel selected: {Channel}", channelId ?? "(none)");

        if (channelId == null)
        {
            Tracker.SetCall(null);
            await WatchChannelAsync(client, Tracker.IncomingCall?.ChannelId, cancellationToken);
            return;
        }

        // Subscribe first, then read participants, so no join in between is missed.
        await WatchChannelAsync(client, channelId, cancellationToken);
        var selected = RpcPayloads.ParseSelectedChannel(
            await client.SendCommandAsync(RpcCommands.GetSelectedVoiceChannel, null, cancellationToken));

        Tracker.SetCall(selected?.ChannelId == channelId
            ? selected
            : new SelectedChannelInfo(channelId, 0, RpcPayloads.GetString(evt.Data, "guild_id"), null, Array.Empty<VoiceStateInfo>()));
    }

    private async Task HandleVoiceStateDeleteAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        if (RpcPayloads.ParseUserId(evt.Data) is not { } userId)
        {
            return;
        }

        if (IsWatchingCurrentCall())
        {
            Tracker.RemoveParticipant(userId);
            return;
        }

        var incoming = Tracker.IncomingCall;
        Logger.LogInformation("VOICE_STATE_DELETE for {User} while ringing on {Channel}", userId, WatchedChannelId);
        if (incoming != null && incoming.From.Id == userId && Tracker.EndIncomingCall(IncomingCallEndReasons.CallerLeft, incoming.ChannelId))
        {
            Logger.LogInformation("Caller {Caller} hung up before the call was answered", incoming.From.Username);
            await WatchChannelAsync(client, null, cancellationToken);
        }
    }

    private bool IsWatchingCurrentCall()
    {
        var current = Tracker.CurrentChannelId;
        return current != null && current == WatchedChannelId;
    }

    /// <summary>
    /// Moves the per-channel subscriptions to <paramref name="channelId"/>. Only one
    /// channel is watched at a time — the current call, or while idle the ringing call —
    /// because <c>VOICE_STATE_*</c> payloads do not say which channel they belong to.
    /// </summary>
    /// <returns>True if at least one subscription was accepted (or nothing needed watching).</returns>
    private async Task<bool> WatchChannelAsync(DiscordRpcClient client, string? channelId, CancellationToken cancellationToken)
    {
        await WatchLock.WaitAsync(cancellationToken);
        try
        {
            if (channelId == WatchedChannelId)
            {
                return true;
            }

            if (WatchedChannelId != null)
            {
                foreach (var evt in RpcEvents.PerChannel)
                {
                    try
                    {
                        await client.UnsubscribeAsync(evt, WatchedChannelId, cancellationToken);
                    }
                    catch (DiscordRpcException ex)
                    {
                        Logger.LogDebug("Unsubscribe {Event} on {Channel} refused: {Message}", evt, WatchedChannelId, ex.Message);
                    }
                }
            }

            WatchedChannelId = channelId;
            if (channelId == null)
            {
                return true;
            }

            var accepted = 0;
            foreach (var evt in RpcEvents.PerChannel)
            {
                try
                {
                    await client.SubscribeAsync(evt, channelId, cancellationToken);
                    accepted++;
                }
                catch (DiscordRpcException ex)
                {
                    Logger.LogInformation("Subscribe {Event} on {Channel} refused: {Message}", evt, channelId, ex.Message);
                }
            }

            return accepted > 0;
        }
        finally
        {
            WatchLock.Release();
        }
    }

    /// <summary>
    /// Waits until <c>--authorize</c> writes a new grant.
    /// </summary>
    private async Task WaitForNewGrantAsync(CancellationToken cancellationToken)
    {
        var initial = Store.LastWriteTimeUtc;
        Logger.LogWarning("Waiting for a new Discord grant — run DiscordAgent --authorize on the PC");

        while (Store.LastWriteTimeUtc == initial || Store.LastWriteTimeUtc == null)
        {
            await Task.Delay(TokenPollInterval, Clock, cancellationToken);
        }

        Logger.LogInformation("New Discord grant found");
    }
}
