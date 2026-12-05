using DiscordAgent.Models;
using DiscordAgent.Rpc;

namespace DiscordAgent.State;

/// <summary>
/// Receives the agent's outgoing state events.
/// </summary>
public interface IAgentEventSink
{
    /// <summary>
    /// Publishes an event. Must not block: it is called under the tracker's lock.
    /// </summary>
    /// <param name="message">The event.</param>
    void Publish(AgentMessage message);
}

/// <summary>
/// The agent's model of Discord: client status, self voice settings, voice connection
/// state, the current call and its participants, any ringing call, and the DM and group
/// calls going on without the user.
/// <para>
/// Every mutation that changes something emits exactly one event, stamped with the next
/// seq, under the same lock that guards the state. Emission order therefore equals seq
/// order, and a <see cref="Snapshot"/> taken at seq N reflects precisely the events up
/// to N — which is what lets the Pi discard anything at or below a snapshot's seq.
/// </para>
/// <para>
/// Mutations that change nothing emit nothing. That is where the
/// <c>VOICE_CONNECTION_STATUS</c> firehose (a repeat every ~5 s) is reduced to
/// transitions only.
/// </para>
/// </summary>
public class CallStateTracker
{
    private readonly IAgentEventSink Sink;
    private readonly AgentSequence Sequence;
    private AgentStatusDto Status = new(DiscordClientStates.Unknown, null);
    private VoiceSettingsDto? VoiceSettings;
    private string? ConnectionState;
    private CallModel? Call;
    private IncomingCallDto? Incoming;

    /// <summary>
    /// DM and group calls the user is not in but the agent watches: the ringing one, and
    /// ones the user left, missed or ignored. Most recent first.
    /// </summary>
    private readonly List<OtherCallModel> OtherCalls = new();

    /// <summary>Recent message notifications, most recent first.</summary>
    private readonly List<MessageNotificationDto> Notifications = new();

    /// <summary>What the last <see cref="OngoingCallsEvent"/> said, so only changes are published.</summary>
    private string PublishedOngoing = string.Empty;

    /// <summary>How many calls without the user are tracked at once; the oldest is dropped.</summary>
    public const int MaxOtherCalls = 4;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallStateTracker"/> class.
    /// </summary>
    /// <param name="sink">Where events go.</param>
    public CallStateTracker(IAgentEventSink sink)
        : this(sink, new AgentSequence())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CallStateTracker"/> class that shares
    /// its seq, and its lock, with the agent's other state.
    /// </summary>
    /// <param name="sink">Where events go.</param>
    /// <param name="sequence">The agent's sequence.</param>
    public CallStateTracker(IAgentEventSink sink, AgentSequence sequence)
    {
        Sink = sink;
        Sequence = sequence;
    }

    private object Gate => Sequence.Gate;

    /// <summary>
    /// The channel of the current call, or null.
    /// </summary>
    public string? CurrentChannelId
    {
        get
        {
            lock (Gate)
            {
                return Call?.ChannelId;
            }
        }
    }

    /// <summary>
    /// The ringing call, or null.
    /// </summary>
    public IncomingCallDto? IncomingCall
    {
        get
        {
            lock (Gate)
            {
                return Incoming;
            }
        }
    }

    /// <summary>
    /// The channels of the calls without the user that are being tracked.
    /// </summary>
    public IReadOnlyList<string> OtherCallChannelIds
    {
        get
        {
            lock (Gate)
            {
                return OtherCalls.Select(c => c.ChannelId).ToList();
            }
        }
    }

    /// <summary>
    /// The PC user's ID, when authenticated.
    /// </summary>
    public string? SelfUserId
    {
        get
        {
            lock (Gate)
            {
                return Status.User?.Id;
            }
        }
    }

    /// <summary>
    /// The current Discord client state, one of <see cref="DiscordClientStates"/>.
    /// </summary>
    public string DiscordState
    {
        get
        {
            lock (Gate)
            {
                return Status.Discord;
            }
        }
    }

    /// <summary>
    /// Returns the full state, stamped with the seq of the last emitted event.
    /// </summary>
    /// <returns>The snapshot.</returns>
    public SnapshotMessage Snapshot()
    {
        lock (Gate)
        {
            return new SnapshotMessage(
                Sequence.InstanceId,
                Sequence.Current,
                new AgentStateDto(Status, VoiceSettings, ConnectionState, Call?.ToDto(), Incoming, OngoingLocked(), Notifications.ToList()));
        }
    }

    /// <summary>
    /// Adds a message notification to the front of the recent list. The list outlives a
    /// Discord disconnect: these are things that happened, not state that may have changed.
    /// </summary>
    /// <param name="notification">The message.</param>
    /// <returns>False if this message was already added.</returns>
    public bool AddNotification(MessageNotificationDto notification)
    {
        lock (Gate)
        {
            if (Notifications.Any(n => n.MessageId == notification.MessageId))
            {
                return false;
            }

            Notifications.Insert(0, notification);
            if (Notifications.Count > AgentProtocol.MaxNotifications)
            {
                Notifications.RemoveRange(AgentProtocol.MaxNotifications, Notifications.Count - AgentProtocol.MaxNotifications);
            }

            Sink.Publish(new NotificationEvent(Sequence.Next(), notification));
            return true;
        }
    }

    /// <summary>
    /// Gives a recent message notification the media it arrived without, once Discord has
    /// attached it (a GIF from the picker is sent as a bare link first). The Pi replaces
    /// the notification by message ID, so the toast fills in where it is.
    /// </summary>
    /// <param name="messageId">The message.</param>
    /// <param name="media">Its media now.</param>
    /// <returns>True if a notification without media was filled in.</returns>
    public bool FillNotificationMedia(string messageId, IReadOnlyList<MessageMediaDto> media)
    {
        lock (Gate)
        {
            var index = Notifications.FindIndex(n => n.MessageId == messageId);
            if (index < 0 || media.Count == 0 || Notifications[index].Media.Count > 0)
            {
                return false;
            }

            var filled = Notifications[index] with { Media = media };
            Notifications[index] = filled;
            Sink.Publish(new NotificationEvent(Sequence.Next(), filled));
            return true;
        }
    }

    /// <summary>
    /// Sets the Discord client status.
    /// </summary>
    /// <param name="discordState">One of <see cref="DiscordClientStates"/>.</param>
    /// <param name="user">The authenticated user, if any.</param>
    public void SetStatus(string discordState, DiscordUserDto? user)
    {
        lock (Gate)
        {
            var next = new AgentStatusDto(discordState, user);
            if (next == Status)
            {
                return;
            }

            Status = next;
            Sink.Publish(new AgentStatusEvent(Sequence.Next(), Status));
        }
    }

    /// <summary>
    /// Sets self mute and deafen.
    /// </summary>
    /// <param name="settings">The settings, or null if unknown.</param>
    public void SetVoiceSettings(VoiceSettingsDto? settings)
    {
        lock (Gate)
        {
            if (settings == VoiceSettings)
            {
                return;
            }

            VoiceSettings = settings;
            Sink.Publish(new VoiceSettingsEvent(Sequence.Next(), VoiceSettings));
        }
    }

    /// <summary>
    /// Sets the voice connection state. Repeats of the current state are dropped.
    /// </summary>
    /// <param name="state">Discord's state string, or null if unknown.</param>
    /// <returns>True if this was a transition and was published.</returns>
    public bool SetConnectionState(string? state)
    {
        lock (Gate)
        {
            if (string.Equals(state, ConnectionState, StringComparison.Ordinal))
            {
                return false;
            }

            ConnectionState = state;
            Sink.Publish(new ConnectionStateEvent(Sequence.Next(), ConnectionState));
            return true;
        }
    }

    /// <summary>
    /// Replaces the current call. Joining the ringing call's channel resolves the ring
    /// as answered. Leaving a DM or group call that others are still in keeps it as a
    /// call going on without the user, so the Pi can offer a way back in.
    /// </summary>
    /// <param name="channel">The call, or null when not in one.</param>
    public void SetCall(SelectedChannelInfo? channel)
    {
        lock (Gate)
        {
            var previous = Call;
            if (previous != null && previous.ChannelId != channel?.ChannelId && IsPrivateCall(previous.ChannelType))
            {
                var others = previous.Participants.Values.Where(p => !p.IsSelf).Select(p => p.User);
                TrackOtherLocked(previous.ChannelId, previous.ChannelType, previous.Name, others);
            }

            Call = channel == null ? null : CallModel.From(channel, Status.User?.Id);
            if (channel != null)
            {
                OtherCalls.RemoveAll(c => c.ChannelId == channel.ChannelId);
            }

            Sink.Publish(new CallStateEvent(Sequence.Next(), Call?.ToDto()));

            if (channel != null && Incoming != null && Incoming.ChannelId == channel.ChannelId)
            {
                EndIncomingLocked(IncomingCallEndReasons.Answered);
            }

            PublishOngoingLocked();
        }
    }

    /// <summary>
    /// Adds or updates a participant in the current call.
    /// </summary>
    /// <param name="state">The participant's voice state.</param>
    public void UpsertParticipant(VoiceStateInfo state)
    {
        lock (Gate)
        {
            if (Call == null)
            {
                return;
            }

            var isSelf = state.User.Id == Status.User?.Id;
            var speaking = Call.Participants.TryGetValue(state.User.Id, out var existing) && existing.Speaking;
            var next = ParticipantModel.From(state, isSelf, speaking);

            if (existing != null && existing == next)
            {
                return;
            }

            Call.Participants[state.User.Id] = next;
            Sink.Publish(new CallStateEvent(Sequence.Next(), Call.ToDto()));
        }
    }

    /// <summary>
    /// Applies a <c>SET_USER_VOICE_SETTINGS</c> response, which carries only volume and
    /// mute, to a participant.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <param name="volume">Their new volume, if known.</param>
    /// <param name="muted">Their new local mute, if known.</param>
    public void ApplyUserVoiceSettings(string userId, double? volume, bool? muted)
    {
        lock (Gate)
        {
            if (Call == null || !Call.Participants.TryGetValue(userId, out var existing))
            {
                return;
            }

            var next = existing with
            {
                Volume = volume ?? existing.Volume,
                Muted = muted ?? existing.Muted
            };

            if (next == existing)
            {
                return;
            }

            Call.Participants[userId] = next;
            Sink.Publish(new CallStateEvent(Sequence.Next(), Call.ToDto()));
        }
    }

    /// <summary>
    /// Removes a participant from the current call.
    /// </summary>
    /// <param name="userId">The participant.</param>
    public void RemoveParticipant(string userId)
    {
        lock (Gate)
        {
            if (Call == null || !Call.Participants.Remove(userId))
            {
                return;
            }

            Sink.Publish(new CallStateEvent(Sequence.Next(), Call.ToDto()));
        }
    }

    /// <summary>
    /// Records that a participant started or stopped speaking.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <param name="speaking">Whether they are speaking.</param>
    public void SetSpeaking(string userId, bool speaking)
    {
        lock (Gate)
        {
            if (Call == null
                || !Call.Participants.TryGetValue(userId, out var existing)
                || existing.Speaking == speaking)
            {
                return;
            }

            Call.Participants[userId] = existing with { Speaking = speaking };
            Sink.Publish(new SpeakingEvent(Sequence.Next(), userId, speaking));
        }
    }

    /// <summary>
    /// Records a ringing call. Ignored if already in that call.
    /// </summary>
    /// <param name="call">The ringing call.</param>
    /// <returns>True if it was recorded.</returns>
    public bool RaiseIncomingCall(IncomingCallDto call)
    {
        lock (Gate)
        {
            if (Call?.ChannelId == call.ChannelId)
            {
                return false;
            }

            if (Incoming != null && Incoming.ChannelId != call.ChannelId)
            {
                EndIncomingLocked(IncomingCallEndReasons.Timeout);
            }

            // The caller is in the call they ring from; the channel read that follows
            // fills in everyone else.
            var tracked = OtherCalls.Find(c => c.ChannelId == call.ChannelId);
            if (tracked == null)
            {
                TrackOtherLocked(call.ChannelId, call.ChannelType ?? 1, call.ChannelName, new[] { call.From });
            }
            else
            {
                tracked.Others.TryAdd(call.From.Id, call.From);
            }

            Incoming = call;
            Sink.Publish(new IncomingCallEvent(Sequence.Next(), call));
            PublishOngoingLocked();
            return true;
        }
    }

    /// <summary>
    /// Applies a fresh read of a channel the user is not in: its name and type, and who
    /// is in its call. Updates the ring on that channel too, so it can name the group.
    /// </summary>
    /// <param name="channel">The channel, from <c>GET_CHANNEL</c>.</param>
    public void ApplyOtherChannel(SelectedChannelInfo channel)
    {
        lock (Gate)
        {
            if (Call?.ChannelId == channel.ChannelId)
            {
                return;
            }

            if (Incoming != null && Incoming.ChannelId == channel.ChannelId)
            {
                var enriched = Incoming with { ChannelType = channel.ChannelType, ChannelName = channel.Name };
                if (enriched != Incoming)
                {
                    Incoming = enriched;
                    Sink.Publish(new IncomingCallEvent(Sequence.Next(), Incoming));
                }
            }

            var others = channel.VoiceStates.Where(s => s.User.Id != Status.User?.Id).Select(s => s.User).ToList();
            if (others.Count == 0 && Incoming?.ChannelId == channel.ChannelId)
            {
                // Read before the caller's own voice state landed: keep what the ring said.
                others = OtherCalls.Find(c => c.ChannelId == channel.ChannelId)?.Others.Values.ToList() ?? others;
            }

            TrackOtherLocked(channel.ChannelId, channel.ChannelType, channel.Name, others);
            PublishOngoingLocked();
        }
    }

    /// <summary>
    /// Records someone joining or updating in a tracked call the user is not in.
    /// </summary>
    /// <param name="channelId">The call's channel.</param>
    /// <param name="state">Their voice state.</param>
    public void UpsertOtherCallParticipant(string channelId, VoiceStateInfo state)
    {
        lock (Gate)
        {
            var call = OtherCalls.Find(c => c.ChannelId == channelId);
            if (call == null || state.User.Id == Status.User?.Id)
            {
                return;
            }

            if (call.Others.TryGetValue(state.User.Id, out var existing) && existing == state.User)
            {
                return;
            }

            call.Others[state.User.Id] = state.User;
            PublishOngoingLocked();
        }
    }

    /// <summary>
    /// Records someone leaving a tracked call the user is not in. When the last person
    /// leaves, the call is over: it stops being tracked, and a ring on it ends as the
    /// caller having left.
    /// </summary>
    /// <param name="channelId">The call's channel.</param>
    /// <param name="userId">Who left.</param>
    /// <returns>True if that ended the call.</returns>
    public bool RemoveOtherCallParticipant(string channelId, string userId)
    {
        lock (Gate)
        {
            var call = OtherCalls.Find(c => c.ChannelId == channelId);
            if (call == null || !call.Others.Remove(userId))
            {
                return false;
            }

            var ended = call.Others.Count == 0;
            if (ended)
            {
                OtherCalls.Remove(call);
                if (Incoming?.ChannelId == channelId)
                {
                    EndIncomingLocked(IncomingCallEndReasons.CallerLeft);
                }
            }

            PublishOngoingLocked();
            return ended;
        }
    }

    /// <summary>
    /// Stops tracking a call without the user when it can no longer be kept accurate,
    /// because Discord refused to report who leaves it. A ringing call is kept: its
    /// timeout still ends it.
    /// </summary>
    /// <param name="channelId">The call's channel.</param>
    public void ForgetOtherCall(string channelId)
    {
        lock (Gate)
        {
            if (Incoming?.ChannelId == channelId || OtherCalls.RemoveAll(c => c.ChannelId == channelId) == 0)
            {
                return;
            }

            PublishOngoingLocked();
        }
    }

    /// <summary>
    /// Ends the ringing call, if it matches.
    /// </summary>
    /// <param name="reason">One of <see cref="IncomingCallEndReasons"/>.</param>
    /// <param name="channelId">Only end it if it is on this channel; null for any.</param>
    /// <returns>True if a ring was ended.</returns>
    public bool EndIncomingCall(string reason, string? channelId = null)
    {
        lock (Gate)
        {
            if (Incoming == null || (channelId != null && Incoming.ChannelId != channelId))
            {
                return false;
            }

            EndIncomingLocked(reason);
            return true;
        }
    }

    /// <summary>
    /// Ends the ringing call if it has been ringing longer than <paramref name="timeout"/>.
    /// </summary>
    /// <param name="now">The current time.</param>
    /// <param name="timeout">How long a ring may last.</param>
    /// <returns>The expired call's channel, or null.</returns>
    public string? ExpireIncomingCall(DateTimeOffset now, TimeSpan timeout)
    {
        lock (Gate)
        {
            if (Incoming == null || now - Incoming.ReceivedAt < timeout)
            {
                return null;
            }

            var channelId = Incoming.ChannelId;
            EndIncomingLocked(IncomingCallEndReasons.Timeout);
            return channelId;
        }
    }

    /// <summary>
    /// Clears everything learned from a Discord connection that has just ended. Nothing
    /// about the call can be known until the next connection reads it back.
    /// </summary>
    /// <param name="discordState">The new client state.</param>
    public void ResetForDisconnect(string discordState)
    {
        lock (Gate)
        {
            EndIncomingLocked(IncomingCallEndReasons.Lost);

            OtherCalls.Clear();
            PublishOngoingLocked();

            if (Call != null)
            {
                Call = null;
                Sink.Publish(new CallStateEvent(Sequence.Next(), null));
            }

            if (VoiceSettings != null)
            {
                VoiceSettings = null;
                Sink.Publish(new VoiceSettingsEvent(Sequence.Next(), null));
            }

            if (ConnectionState != null)
            {
                ConnectionState = null;
                Sink.Publish(new ConnectionStateEvent(Sequence.Next(), null));
            }

            var status = new AgentStatusDto(discordState, Status.User);
            if (status != Status)
            {
                Status = status;
                Sink.Publish(new AgentStatusEvent(Sequence.Next(), Status));
            }
        }
    }

    private void EndIncomingLocked(string reason)
    {
        if (Incoming == null)
        {
            return;
        }

        var channelId = Incoming.ChannelId;
        Incoming = null;
        Sink.Publish(new IncomingCallEndedEvent(Sequence.Next(), channelId, reason));

        // A ring that stopped while its call goes on (timed out, ignored) is now a call
        // going on without the user.
        PublishOngoingLocked();
    }

    private static bool IsPrivateCall(int channelType) => channelType is 1 or 3;

    private void TrackOtherLocked(string channelId, int channelType, string? name, IEnumerable<DiscordUserDto> others)
    {
        OtherCalls.RemoveAll(c => c.ChannelId == channelId);

        var model = new OtherCallModel(channelId, channelType, name);
        foreach (var user in others)
        {
            model.Others[user.Id] = user;
        }

        if (model.Others.Count == 0)
        {
            return;
        }

        OtherCalls.Insert(0, model);
        if (OtherCalls.Count > MaxOtherCalls)
        {
            OtherCalls.RemoveAt(OtherCalls.Count - 1);
        }
    }

    /// <summary>
    /// The calls without the user worth showing: tracked, someone in them, and neither
    /// the current call nor the ringing one (which has its own screen).
    /// </summary>
    private List<OngoingCallDto> OngoingLocked()
    {
        return OtherCalls
            .Where(c => c.ChannelId != Call?.ChannelId && c.ChannelId != Incoming?.ChannelId && c.Others.Count > 0)
            .Select(c => c.ToDto())
            .ToList();
    }

    private void PublishOngoingLocked()
    {
        var ongoing = OngoingLocked();
        var signature = string.Join(
            ";",
            ongoing.Select(c => $"{c.ChannelId}|{c.ChannelType}|{c.Name}|{string.Join(",", c.Participants.Select(p => $"{p.Id}:{p.DisplayName}:{p.AvatarUrl}"))}"));

        if (signature == PublishedOngoing)
        {
            return;
        }

        PublishedOngoing = signature;
        Sink.Publish(new OngoingCallsEvent(Sequence.Next(), ongoing));
    }

    /// <summary>
    /// Mutable call state; only ever touched under the tracker's lock.
    /// </summary>
    private sealed class CallModel
    {
        public required string ChannelId { get; init; }

        public required int ChannelType { get; init; }

        public string? GuildId { get; init; }

        public string? Name { get; init; }

        public Dictionary<string, ParticipantModel> Participants { get; } = new(StringComparer.Ordinal);

        public static CallModel From(SelectedChannelInfo channel, string? selfUserId)
        {
            var model = new CallModel
            {
                ChannelId = channel.ChannelId,
                ChannelType = channel.ChannelType,
                GuildId = channel.GuildId,
                Name = channel.Name
            };

            foreach (var state in channel.VoiceStates)
            {
                model.Participants[state.User.Id] = ParticipantModel.From(state, state.User.Id == selfUserId, speaking: false);
            }

            return model;
        }

        public CallDto ToDto()
        {
            // Self first, then by name, so the order is stable across updates.
            var participants = Participants.Values
                .OrderByDescending(p => p.IsSelf)
                .ThenBy(p => p.User.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(p => p.ToDto())
                .ToList();

            return new CallDto(ChannelId, ChannelType, GuildId, Name, participants);
        }
    }

    /// <summary>
    /// A call without the user; only ever touched under the tracker's lock.
    /// </summary>
    private sealed class OtherCallModel
    {
        public OtherCallModel(string channelId, int channelType, string? name)
        {
            ChannelId = channelId;
            ChannelType = channelType;
            Name = name;
        }

        public string ChannelId { get; }

        public int ChannelType { get; }

        public string? Name { get; }

        /// <summary>Everyone in it but the user, in the order they were seen.</summary>
        public Dictionary<string, DiscordUserDto> Others { get; } = new(StringComparer.Ordinal);

        public OngoingCallDto ToDto() => new(ChannelId, ChannelType, Name, Others.Values.ToList());
    }

    private sealed record ParticipantModel(
        DiscordUserDto User,
        bool IsSelf,
        double Volume,
        bool Muted,
        bool SelfMute,
        bool SelfDeaf,
        bool Speaking)
    {
        public static ParticipantModel From(VoiceStateInfo state, bool isSelf, bool speaking)
        {
            return new ParticipantModel(state.User, isSelf, state.Volume, state.Muted, state.SelfMute, state.SelfDeaf, speaking);
        }

        public ParticipantDto ToDto()
        {
            return new ParticipantDto(User, IsSelf, Volume, Muted, SelfMute, SelfDeaf, Speaking);
        }
    }
}
