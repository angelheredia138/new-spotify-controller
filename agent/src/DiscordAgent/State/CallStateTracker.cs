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
/// state, the current call and its participants, and any ringing call.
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
    private readonly object Gate = new();
    private readonly IAgentEventSink Sink;
    private readonly string InstanceId = Guid.NewGuid().ToString("N");

    private long Seq;
    private AgentStatusDto Status = new(DiscordClientStates.Unknown, null);
    private VoiceSettingsDto? VoiceSettings;
    private string? ConnectionState;
    private CallModel? Call;
    private IncomingCallDto? Incoming;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallStateTracker"/> class.
    /// </summary>
    /// <param name="sink">Where events go.</param>
    public CallStateTracker(IAgentEventSink sink)
    {
        Sink = sink;
    }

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
                InstanceId,
                Seq,
                new AgentStateDto(Status, VoiceSettings, ConnectionState, Call?.ToDto(), Incoming));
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
            Sink.Publish(new AgentStatusEvent(++Seq, Status));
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
            Sink.Publish(new VoiceSettingsEvent(++Seq, VoiceSettings));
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
            Sink.Publish(new ConnectionStateEvent(++Seq, ConnectionState));
            return true;
        }
    }

    /// <summary>
    /// Replaces the current call. Joining the ringing call's channel resolves the ring
    /// as answered.
    /// </summary>
    /// <param name="channel">The call, or null when not in one.</param>
    public void SetCall(SelectedChannelInfo? channel)
    {
        lock (Gate)
        {
            Call = channel == null ? null : CallModel.From(channel, Status.User?.Id);
            Sink.Publish(new CallStateEvent(++Seq, Call?.ToDto()));

            if (channel != null && Incoming != null && Incoming.ChannelId == channel.ChannelId)
            {
                EndIncomingLocked(IncomingCallEndReasons.Answered);
            }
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
            Sink.Publish(new CallStateEvent(++Seq, Call.ToDto()));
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
            Sink.Publish(new CallStateEvent(++Seq, Call.ToDto()));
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

            Sink.Publish(new CallStateEvent(++Seq, Call.ToDto()));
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
            Sink.Publish(new SpeakingEvent(++Seq, userId, speaking));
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

            Incoming = call;
            Sink.Publish(new IncomingCallEvent(++Seq, call));
            return true;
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

            if (Call != null)
            {
                Call = null;
                Sink.Publish(new CallStateEvent(++Seq, null));
            }

            if (VoiceSettings != null)
            {
                VoiceSettings = null;
                Sink.Publish(new VoiceSettingsEvent(++Seq, null));
            }

            if (ConnectionState != null)
            {
                ConnectionState = null;
                Sink.Publish(new ConnectionStateEvent(++Seq, null));
            }

            var status = new AgentStatusDto(discordState, Status.User);
            if (status != Status)
            {
                Status = status;
                Sink.Publish(new AgentStatusEvent(++Seq, Status));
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
        Sink.Publish(new IncomingCallEndedEvent(++Seq, channelId, reason));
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
