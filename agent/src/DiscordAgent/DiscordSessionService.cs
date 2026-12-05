using DiscordAgent.Audio;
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
    private static readonly TimeSpan RingCheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>What a known DM or group channel with no call is watched for.</summary>
    private static readonly IReadOnlyList<string> IdleChannelEvents = new[] { RpcEvents.VoiceStateCreate };

    private readonly DiscordPipeLocator PipeLocator;
    private readonly DiscordConnector Connector;
    private readonly DiscordAuthenticator Authenticator;
    private readonly TokenStore Store;
    private readonly CallStateTracker Tracker;
    private readonly KnownCallChannels KnownChannels;
    private readonly RingSilencer Silencer;
    private readonly DiscordAppOptions Options;
    private readonly TimeProvider Clock;
    private readonly ILogger<DiscordSessionService> Logger;
    private readonly RpcReconnectPolicy ReconnectPolicy = new();
    private readonly SemaphoreSlim WatchLock = new(1, 1);

    private volatile DiscordRpcClient? ReadyClientValue;
    /// <summary>Per-channel subscriptions held right now: channel → events.</summary>
    private readonly Dictionary<string, HashSet<string>> Subscriptions = new(StringComparer.Ordinal);

    /// <summary>
    /// Discord refused <c>MESSAGE_CREATE</c> on this connection: the grant predates
    /// <c>messages.read</c>. Messages then come only from notifications.
    /// </summary>
    private bool MessageEventsRefused;

    /// <summary>
    /// Channels where Discord refused <c>MESSAGE_CREATE</c>, per connection, so it is not
    /// asked again on every sync. Without <c>messages.read</c> every channel answers
    /// <c>4005 Invalid channel id</c> (seen live, 2026-12-02).
    /// </summary>
    private readonly HashSet<string> MessageRefusedChannels = new(StringComparer.Ordinal);

    /// <summary>
    /// What message titles call each channel, per connection: the label from Discord's own
    /// notification title when one has arrived, else one read with <c>GET_CHANNEL</c>.
    /// Null for DMs. A rename drops the entry.
    /// </summary>
    private readonly Dictionary<string, string?> ChannelLabels = new(StringComparer.Ordinal);

    /// <summary>Discord's message type for a group being renamed.</summary>
    private const int ChannelNameChangeType = 4;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordSessionService"/> class.
    /// </summary>
    /// <param name="pipeLocator">The pipe locator.</param>
    /// <param name="connector">The connector.</param>
    /// <param name="authenticator">The authenticator.</param>
    /// <param name="store">The token store.</param>
    /// <param name="tracker">The state tracker.</param>
    /// <param name="knownChannels">The DM and group channels watched for calls starting.</param>
    /// <param name="silencer">Silences Discord for an ignored ring.</param>
    /// <param name="options">The Discord application options.</param>
    /// <param name="clock">The time provider.</param>
    /// <param name="logger">The logger instance.</param>
    public DiscordSessionService(
        DiscordPipeLocator pipeLocator,
        DiscordConnector connector,
        DiscordAuthenticator authenticator,
        TokenStore store,
        CallStateTracker tracker,
        KnownCallChannels knownChannels,
        RingSilencer silencer,
        IOptions<DiscordAppOptions> options,
        TimeProvider clock,
        ILogger<DiscordSessionService> logger)
    {
        PipeLocator = pipeLocator;
        Connector = connector;
        Authenticator = authenticator;
        Store = store;
        Tracker = tracker;
        KnownChannels = knownChannels;
        Silencer = silencer;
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
        Silencer.RestoreLeftovers();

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

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        Silencer.Restore("the agent is stopping");
        await base.StopAsync(cancellationToken);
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
            Subscriptions.Clear();
            ChannelLabels.Clear();
            MessageRefusedChannels.Clear();
            MessageEventsRefused = false;
            Silencer.Restore("the Discord connection ended");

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
        // between is missed. This also watches the known DM and group channels.
        var selected = await GetSelectedChannelAsync(client, cancellationToken);
        RememberCallChannel(selected);
        await SyncWatchesAsync(client, cancellationToken, joiningChannelId: selected?.ChannelId);

        if (selected != null)
        {
            selected = await GetSelectedChannelAsync(client, cancellationToken);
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
                LogRaw(evt.Name, evt.Data);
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
                    await SyncWatchesAsync(client, cancellationToken);
                }

                Silencer.Tick(Clock.GetUtcNow());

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
                if (RpcPayloads.ParseVoiceState(evt.Data) is { } state)
                {
                    var channelId = EventChannel(evt);
                    if (evt.Name == RpcEvents.VoiceStateCreate && channelId != null && IsIdleKnownChannel(channelId))
                    {
                        await HandleCallStartedAsync(client, channelId, state, cancellationToken);
                    }
                    else if (channelId == Tracker.CurrentChannelId)
                    {
                        Tracker.UpsertParticipant(state);
                    }
                    else if (channelId != null)
                    {
                        Tracker.UpsertOtherCallParticipant(channelId, state);
                    }
                }

                break;

            case RpcEvents.VoiceStateDelete:
                await HandleVoiceStateDeleteAsync(client, evt, cancellationToken);
                break;

            case RpcEvents.MessageCreate:
                await HandleMessageCreatedAsync(client, evt, cancellationToken);
                break;

            case RpcEvents.MessageUpdate:
                HandleMessageUpdated(evt);
                break;

            case RpcEvents.SpeakingStart:
            case RpcEvents.SpeakingStop:
                if (RpcPayloads.ParseUserId(evt.Data) is { } speakerId && EventChannel(evt) == Tracker.CurrentChannelId)
                {
                    Tracker.SetSpeaking(speakerId, evt.Name == RpcEvents.SpeakingStart);
                }

                break;
        }
    }

    /// <summary>
    /// The channel a per-channel event belongs to. Discord includes <c>channel_id</c> in
    /// <c>VOICE_STATE_*</c> and <c>SPEAKING_*</c> payloads (seen live, 2026-11-27), which
    /// is what lets several calls be watched at once. Should a payload ever lack it, it is
    /// taken to be the current call's, the only safe reading.
    /// </summary>
    private string? EventChannel(RpcEvent evt)
    {
        return RpcPayloads.GetString(evt.Data, "channel_id") ?? Tracker.CurrentChannelId;
    }

    private async Task HandleNotificationAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        var call = RpcPayloads.TryParseIncomingCall(evt.Data, Tracker.SelfUserId, Clock.GetUtcNow());
        if (call == null)
        {
            await HandleMessageNotificationAsync(client, evt, cancellationToken);
            return;
        }

        KnownChannels.Remember(call.ChannelId);

        if (Tracker.IncomingCall?.ChannelId == call.ChannelId)
        {
            // Already raised from the caller joining voice, which can arrive first.
            return;
        }

        Logger.LogInformation("Incoming call from {Caller} on {Channel}", call.From.Username, call.ChannelId);

        // A new ring must be heard, even if an earlier one was ignored.
        Silencer.Restore("a new call is ringing");

        if (!Tracker.RaiseIncomingCall(call))
        {
            return;
        }

        // Watch the ringing channel (even while in another call) so everyone leaving can
        // end the ring, then read it for the group's name and who is already in it.
        // Subscribing first means nobody joining in between is missed.
        await SyncWatchesAsync(client, cancellationToken);
        await ReadOtherChannelAsync(client, call.ChannelId, cancellationToken);
    }

    /// <summary>
    /// Passes a message's desktop notification on to the Pi, which shows it as a toast.
    /// Discord raises these only when it would show a desktop notification: not while
    /// its window is focused, and not on Do Not Disturb. So a DM or group that messages
    /// the user is remembered and watched from then on: its later messages arrive as
    /// <c>MESSAGE_CREATE</c> (focused or not), and a call starting there is seen too.
    /// </summary>
    private async Task HandleMessageNotificationAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        if (!Options.ForwardMessageNotifications
            || RpcPayloads.TryParseMessageNotification(evt.Data, Tracker.SelfUserId, Clock.GetUtcNow()) is not { } message)
        {
            return;
        }

        if (Tracker.AddNotification(message))
        {
            // Never the text: the log stays free of what people wrote.
            Logger.LogInformation(
                "Message notification from {Author} on {Channel} ({MediaCount} media)",
                message.Author.Username,
                message.ChannelId,
                message.Media.Count);
        }

        // Discord's own label for the group (its name, or its members when unnamed) is the
        // best title for its messages that arrive without a notification.
        if (message.GuildId == null && RpcPayloads.ParseTitleLabel(evt.Data) is { } label)
        {
            ChannelLabels[message.ChannelId] = label;
        }

        if (message.GuildId == null && KnownChannels.Remember(message.ChannelId))
        {
            await SyncWatchesAsync(client, cancellationToken);
        }
    }

    /// <summary>
    /// A message posted in a watched channel. Unlike its notification, this arrives while
    /// the Discord window is focused. When both arrive, the second is dropped by message ID.
    /// </summary>
    private async Task HandleMessageCreatedAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        if (!Options.ForwardMessageNotifications || RpcPayloads.GetString(evt.Data, "channel_id") is not { } channelId)
        {
            return;
        }

        if (evt.Data.TryGetProperty("message", out var raw)
            && raw.ValueKind == System.Text.Json.JsonValueKind.Object
            && raw.TryGetProperty("type", out var type)
            && type.TryGetInt32(out var messageType)
            && messageType == ChannelNameChangeType)
        {
            // Renamed: read the label afresh next time.
            ChannelLabels.Remove(channelId);
            return;
        }

        var name = await ChannelLabelAsync(client, channelId, cancellationToken);
        if (RpcPayloads.TryParseCreatedMessage(evt.Data, Tracker.SelfUserId, name, Clock.GetUtcNow()) is not { } message)
        {
            return;
        }

        if (Tracker.AddNotification(message))
        {
            // Never the text: the log stays free of what people wrote.
            Logger.LogInformation(
                "Message from {Author} on {Channel} ({MediaCount} media)",
                message.Author.Username,
                message.ChannelId,
                message.Media.Count);
        }
    }

    /// <summary>
    /// A message in a watched channel changed. The one change worth passing on: a message
    /// shown without media (a GIF sent as a bare link) now has its GIF attached.
    /// </summary>
    private void HandleMessageUpdated(RpcEvent evt)
    {
        if (!Options.ForwardMessageNotifications
            || RpcPayloads.TryParseMessageMediaUpdate(evt.Data) is not { } update
            || !Tracker.FillNotificationMedia(update.MessageId, update.Media))
        {
            return;
        }

        Logger.LogInformation("Message {Message} got its media ({MediaCount})", update.MessageId, update.Media.Count);
    }

    /// <summary>
    /// What a message title calls a channel: see <see cref="ChannelLabels"/>. Null for
    /// DMs and channels Discord won't read.
    /// </summary>
    private async Task<string?> ChannelLabelAsync(DiscordRpcClient client, string channelId, CancellationToken cancellationToken)
    {
        if (ChannelLabels.TryGetValue(channelId, out var cached))
        {
            return cached;
        }

        string? label = null;
        try
        {
            var data = await client.SendCommandAsync(RpcCommands.GetChannel, new { ChannelId = channelId }, cancellationToken);
            LogRaw(RpcCommands.GetChannel, data);
            label = RpcPayloads.ChannelLabel(data, Tracker.SelfUserId);
        }
        catch (DiscordRpcException ex)
        {
            Logger.LogInformation("Discord refused to read channel {Channel}: {Message}", channelId, ex.Message);
        }

        ChannelLabels[channelId] = label;
        return label;
    }

    /// <summary>
    /// A known DM or group channel with nothing going on in it, as far as the agent knows:
    /// not the current call, not ringing, not a call going on without the user. Someone
    /// joining voice in one is a call starting.
    /// </summary>
    private bool IsIdleKnownChannel(string channelId)
    {
        return channelId != Tracker.CurrentChannelId
            && Tracker.IncomingCall?.ChannelId != channelId
            && !Tracker.OtherCallChannelIds.Contains(channelId)
            && KnownChannels.Contains(channelId);
    }

    /// <summary>
    /// Someone joined voice in an idle known channel. A call starting rings everyone else
    /// in a DM or group, so this is a ring, the one way to see a ring while the Discord
    /// window is focused: Discord shows no desktop notification then, so it sends no
    /// <c>NOTIFICATION_CREATE</c>. When that event does arrive too, it is folded into
    /// this ring. A join to a group call that was already going (with others in it)
    /// is not a ring; that call is tracked as one going on without the user.
    /// </summary>
    private async Task HandleCallStartedAsync(DiscordRpcClient client, string channelId, VoiceStateInfo state, CancellationToken cancellationToken)
    {
        var selfId = Tracker.SelfUserId;
        if (state.User.Id == selfId)
        {
            // The user starting or joining a call here: VOICE_CHANNEL_SELECT covers it.
            return;
        }

        SelectedChannelInfo? channel = null;
        try
        {
            var data = await client.SendCommandAsync(RpcCommands.GetChannel, new { ChannelId = channelId }, cancellationToken);
            LogRaw(RpcCommands.GetChannel, data);
            channel = RpcPayloads.ParseSelectedChannel(data);
        }
        catch (DiscordRpcException ex)
        {
            Logger.LogInformation("Discord refused to read channel {Channel}: {Message}", channelId, ex.Message);
        }

        if (channel != null && channel.VoiceStates.Any(s => s.User.Id == selfId))
        {
            return;
        }

        if (channel != null && channel.VoiceStates.Count(s => s.User.Id != selfId) > 1)
        {
            Logger.LogInformation("{Caller} joined a call already going on {Channel}", state.User.Username, channelId);
            Tracker.ApplyOtherChannel(channel);
            await SyncWatchesAsync(client, cancellationToken);
            return;
        }

        Logger.LogInformation("Incoming call from {Caller} on {Channel} (seen joining voice)", state.User.Username, channelId);
        KnownChannels.Remember(channelId);
        Silencer.Restore("a new call is ringing");

        var call = new IncomingCallDto(channelId, state.User, Clock.GetUtcNow(), channel?.ChannelType, channel?.Name);
        if (!Tracker.RaiseIncomingCall(call))
        {
            return;
        }

        await SyncWatchesAsync(client, cancellationToken);
        if (channel != null)
        {
            Tracker.ApplyOtherChannel(channel);
        }
    }

    /// <summary>
    /// Remembers a DM or group call's channel, so a call starting there later is seen.
    /// </summary>
    private void RememberCallChannel(SelectedChannelInfo? channel)
    {
        if (channel is { ChannelType: 1 or 3 })
        {
            KnownChannels.Remember(channel.ChannelId);
        }
    }

    private async Task HandleChannelSelectAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        var channelId = RpcPayloads.GetString(evt.Data, "channel_id");
        Logger.LogInformation("Voice channel selected: {Channel}", channelId ?? "(none)");

        if (channelId == null)
        {
            // Leaving keeps the call, if others are still in it, as one going on without
            // the user; its voice states stay watched so the Pi knows when it ends.
            Tracker.SetCall(null);
            await SyncWatchesAsync(client, cancellationToken);
            return;
        }

        // In a call now: whatever was silenced for an ignored ring must be heard.
        Silencer.Restore("joined a call");

        // Subscribe first, then read participants, so no join in between is missed.
        await SyncWatchesAsync(client, cancellationToken, joiningChannelId: channelId);
        var selected = await GetSelectedChannelAsync(client, cancellationToken);
        RememberCallChannel(selected?.ChannelId == channelId ? selected : null);

        Tracker.SetCall(selected?.ChannelId == channelId
            ? selected
            : new SelectedChannelInfo(channelId, 0, RpcPayloads.GetString(evt.Data, "guild_id"), null, Array.Empty<VoiceStateInfo>()));
        await SyncWatchesAsync(client, cancellationToken);
    }

    private async Task HandleVoiceStateDeleteAsync(DiscordRpcClient client, RpcEvent evt, CancellationToken cancellationToken)
    {
        if (RpcPayloads.ParseUserId(evt.Data) is not { } userId)
        {
            return;
        }

        var channelId = EventChannel(evt);
        if (channelId == Tracker.CurrentChannelId)
        {
            Tracker.RemoveParticipant(userId);
            return;
        }

        if (channelId == null || !Tracker.RemoveOtherCallParticipant(channelId, userId))
        {
            return;
        }

        // The last person left: the call is over, and so is any ring on it.
        Logger.LogInformation("The call on {Channel} ended without the user", channelId);
        Silencer.RestoreSoonFor(channelId, Clock.GetUtcNow());
        await SyncWatchesAsync(client, cancellationToken);
    }

    /// <summary>
    /// Ignores a ringing call: the Pi stops showing it, and Discord's ringtone on the PC
    /// is silenced until the ring is over, without touching a call the user is in. The
    /// call stays known as one going on without the user, so it can still be joined.
    /// </summary>
    /// <param name="channelId">The ring to ignore; null for whichever is ringing.</param>
    public void IgnoreIncomingCall(string? channelId)
    {
        var ring = Tracker.IncomingCall;
        if (ring == null || (channelId != null && ring.ChannelId != channelId)
            || !Tracker.EndIncomingCall(IncomingCallEndReasons.Dismissed, ring.ChannelId))
        {
            return;
        }

        Silencer.Silence(ring.ChannelId, ring.ReceivedAt + Options.IncomingCallTimeout, inCall: Tracker.CurrentChannelId != null);
    }

    private async Task<SelectedChannelInfo?> GetSelectedChannelAsync(DiscordRpcClient client, CancellationToken cancellationToken)
    {
        var data = await client.SendCommandAsync(RpcCommands.GetSelectedVoiceChannel, null, cancellationToken);
        LogRaw(RpcCommands.GetSelectedVoiceChannel, data);
        return RpcPayloads.ParseSelectedChannel(data);
    }

    /// <summary>
    /// Reads a channel the user is not in, for its name and who is in its call. Best
    /// effort: without it the ring still shows the caller.
    /// </summary>
    private async Task ReadOtherChannelAsync(DiscordRpcClient client, string channelId, CancellationToken cancellationToken)
    {
        try
        {
            var data = await client.SendCommandAsync(RpcCommands.GetChannel, new { ChannelId = channelId }, cancellationToken);
            LogRaw(RpcCommands.GetChannel, data);
            if (RpcPayloads.ParseSelectedChannel(data) is { } channel)
            {
                Tracker.ApplyOtherChannel(channel);
            }
        }
        catch (DiscordRpcException ex)
        {
            Logger.LogInformation("Discord refused to read channel {Channel}: {Message}", channelId, ex.Message);
        }
    }

    private void LogRaw(string name, System.Text.Json.JsonElement data)
    {
        if (Options.LogRawEvents)
        {
            Logger.LogInformation("RPC {Name}: {Payload}", name, RpcPayloads.ToRedactedJson(data));
        }
    }

    /// <summary>
    /// Brings the per-channel subscriptions in line with what the tracker knows: every
    /// event for the current call (or the one being joined), and voice states for the
    /// ringing call and the calls going on without the user. Events carry their channel,
    /// so any number can be watched at once.
    /// <para>
    /// A call without the user whose voice states Discord refuses to report is dropped:
    /// without them, nobody leaving would be seen and it would never go away.
    /// </para>
    /// </summary>
    private async Task SyncWatchesAsync(DiscordRpcClient client, CancellationToken cancellationToken, string? joiningChannelId = null)
    {
        await WatchLock.WaitAsync(cancellationToken);
        try
        {
            var (desired, idle) = DesiredWatches(joiningChannelId);

            foreach (var (channelId, events) in Subscriptions.ToList())
            {
                var keep = desired.TryGetValue(channelId, out var wanted) ? wanted : Array.Empty<string>();
                foreach (var evt in events.Except(keep).ToList())
                {
                    try
                    {
                        await client.UnsubscribeAsync(evt, channelId, cancellationToken);
                    }
                    catch (DiscordRpcException ex)
                    {
                        Logger.LogDebug("Unsubscribe {Event} on {Channel} refused: {Message}", evt, channelId, ex.Message);
                    }

                    events.Remove(evt);
                }

                if (events.Count == 0)
                {
                    Subscriptions.Remove(channelId);
                }
            }

            foreach (var (channelId, events) in desired)
            {
                if (!Subscriptions.TryGetValue(channelId, out var have))
                {
                    have = new HashSet<string>(StringComparer.Ordinal);
                    Subscriptions[channelId] = have;
                }

                await SubscribeMissingAsync(client, channelId, events, have, cancellationToken);

                if (idle.Contains(channelId))
                {
                    if (have.Count == 0)
                    {
                        // Left the group, or it is gone: stop asking on every sync.
                        KnownChannels.Forget(channelId);
                        Subscriptions.Remove(channelId);
                    }

                    continue;
                }

                if (!have.Contains(RpcEvents.VoiceStateDelete) && channelId != joiningChannelId && channelId != Tracker.CurrentChannelId)
                {
                    Tracker.ForgetOtherCall(channelId);
                }

                if (have.Count == 0)
                {
                    Subscriptions.Remove(channelId);
                }
            }
        }
        finally
        {
            WatchLock.Release();
        }
    }

    /// <summary>
    /// The per-channel subscriptions the tracker's state calls for: channel → events, and
    /// which of those channels are idle known ones. Every watched channel also gets
    /// <c>MESSAGE_CREATE</c> and <c>MESSAGE_UPDATE</c>, unless forwarding is off or Discord
    /// refused them.
    /// </summary>
    private (Dictionary<string, IReadOnlyList<string>> Desired, HashSet<string> Idle) DesiredWatches(string? joiningChannelId)
    {
        var desired = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        // Known DM and group channels: a join is all it takes to see a call start.
        // Anything more specific below replaces this.
        foreach (var channelId in KnownChannels.All)
        {
            desired[channelId] = IdleChannelEvents;
        }

        foreach (var channelId in Tracker.OtherCallChannelIds)
        {
            desired[channelId] = RpcEvents.VoiceStates;
        }

        if (Tracker.IncomingCall is { } ring)
        {
            desired[ring.ChannelId] = RpcEvents.VoiceStates;
        }

        if ((joiningChannelId ?? Tracker.CurrentChannelId) is { } current)
        {
            desired[current] = RpcEvents.PerChannel;
        }

        var idle = desired.Where(d => ReferenceEquals(d.Value, IdleChannelEvents)).Select(d => d.Key).ToHashSet(StringComparer.Ordinal);

        if (Options.ForwardMessageNotifications && !MessageEventsRefused)
        {
            foreach (var channelId in desired.Keys.ToList())
            {
                desired[channelId] = desired[channelId].Concat(RpcEvents.Messages).ToList();
            }
        }

        return (desired, idle);
    }

    /// <summary>
    /// Subscribes to whichever of <paramref name="events"/> on a channel are not held yet,
    /// adding each one Discord accepts to <paramref name="have"/>.
    /// </summary>
    private async Task SubscribeMissingAsync(
        DiscordRpcClient client,
        string channelId,
        IReadOnlyList<string> events,
        HashSet<string> have,
        CancellationToken cancellationToken)
    {
        foreach (var evt in events.Where(e => !have.Contains(e)).ToList())
        {
            var isMessageEvent = RpcEvents.Messages.Contains(evt);
            if (isMessageEvent && (MessageEventsRefused || MessageRefusedChannels.Contains(channelId)))
            {
                continue;
            }

            try
            {
                await client.SubscribeAsync(evt, channelId, cancellationToken);
                have.Add(evt);
            }
            catch (DiscordRpcException ex) when (isMessageEvent && ex.Code == DiscordRpcException.NotAuthenticatedCode)
            {
                // Once per connection, not once per channel per sync.
                MessageEventsRefused = true;
                Logger.LogWarning(
                    "Discord refused message events ({Message}); messages will show only while Discord is in the background. Run DiscordAgent --authorize to grant messages.read",
                    ex.RpcMessage);
            }
            catch (DiscordRpcException ex)
            {
                if (isMessageEvent)
                {
                    MessageRefusedChannels.Add(channelId);
                }

                Logger.LogInformation("Subscribe {Event} on {Channel} refused: {Message}", evt, channelId, ex.Message);
            }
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
