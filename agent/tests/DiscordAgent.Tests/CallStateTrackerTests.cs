using DiscordAgent.Models;
using DiscordAgent.Rpc;
using DiscordAgent.State;

namespace DiscordAgent.Tests;

/// <summary>
/// The tracker is where the VOICE_CONNECTION_STATUS firehose becomes transitions only,
/// and where seq order is guaranteed.
/// </summary>
public class CallStateTrackerTests
{
    private const string ChannelId = "669304081109745703";
    private static readonly DiscordUserDto Self = new("1", "self", "Self", null);
    private static readonly DiscordUserDto Friend = new("2", "friend", "Friend", null);
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static (CallStateTracker Tracker, RecordingSink Sink) Create()
    {
        var sink = new RecordingSink();
        var tracker = new CallStateTracker(sink);
        tracker.SetStatus(DiscordClientStates.Ready, Self);
        sink.Messages.Clear();
        return (tracker, sink);
    }

    private static SelectedChannelInfo Channel(params DiscordUserDto[] users) =>
        new(ChannelId, 1, null, null, users.Select(u => new VoiceStateInfo(u, 100, false, false, false)).ToList());

    [Fact]
    public void RepeatedConnectionStatesAreSuppressed()
    {
        var (tracker, sink) = Create();

        Assert.True(tracker.SetConnectionState("VOICE_CONNECTED"));
        Assert.False(tracker.SetConnectionState("VOICE_CONNECTED"));
        Assert.False(tracker.SetConnectionState("VOICE_CONNECTED"));

        Assert.Single(sink.Messages);
    }

    [Fact]
    public void EveryTransitionIsKeptInOrder()
    {
        var (tracker, sink) = Create();
        var sequence = new[] { "AWAITING_ENDPOINT", "CONNECTING", "AUTHENTICATING", "VOICE_CONNECTING", "VOICE_CONNECTED" };

        foreach (var state in sequence)
        {
            tracker.SetConnectionState(state);
            tracker.SetConnectionState(state);
        }

        Assert.Equal(sequence, sink.Messages.Cast<ConnectionStateEvent>().Select(e => e.State));
    }

    [Fact]
    public void SeqIncreasesByOnePerEventAndTheSnapshotCarriesTheLatest()
    {
        var (tracker, sink) = Create();

        tracker.SetVoiceSettings(new VoiceSettingsDto(true, false));
        tracker.SetConnectionState("DISCONNECTED");
        tracker.SetCall(Channel(Self, Friend));

        var seqs = sink.Messages.Cast<AgentEvent>().Select(e => e.Seq).ToList();
        Assert.Equal(Enumerable.Range((int)seqs[0], seqs.Count).Select(i => (long)i), seqs);
        Assert.Equal(seqs[^1], tracker.Snapshot().Seq);
    }

    [Fact]
    public void UnchangedValuesEmitNothing()
    {
        var (tracker, sink) = Create();

        tracker.SetVoiceSettings(new VoiceSettingsDto(false, false));
        tracker.SetVoiceSettings(new VoiceSettingsDto(false, false));
        tracker.SetStatus(DiscordClientStates.Ready, Self);

        Assert.Single(sink.Messages);
    }

    [Fact]
    public void SpeakingIsReportedOnlyOnChangeAndOnlyForParticipants()
    {
        var (tracker, sink) = Create();
        tracker.SetCall(Channel(Self, Friend));
        sink.Messages.Clear();

        tracker.SetSpeaking(Friend.Id, true);
        tracker.SetSpeaking(Friend.Id, true);
        tracker.SetSpeaking("999", true);
        tracker.SetSpeaking(Friend.Id, false);

        Assert.Equal(new[] { true, false }, sink.Messages.Cast<SpeakingEvent>().Select(e => e.Speaking));
    }

    [Fact]
    public void JoiningTheRingingChannelResolvesTheRingAsAnswered()
    {
        var (tracker, sink) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto(ChannelId, Friend, Now));

        tracker.SetCall(Channel(Self, Friend));

        var ended = Assert.Single(sink.Messages.OfType<IncomingCallEndedEvent>());
        Assert.Equal(IncomingCallEndReasons.Answered, ended.Reason);
        Assert.Null(tracker.IncomingCall);
    }

    [Fact]
    public void ARingForTheCurrentCallIsIgnored()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel(Self, Friend));

        Assert.False(tracker.RaiseIncomingCall(new IncomingCallDto(ChannelId, Friend, Now)));
        Assert.Null(tracker.IncomingCall);
    }

    [Fact]
    public void ARingExpiresOnlyAfterTheTimeout()
    {
        var (tracker, _) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto(ChannelId, Friend, Now));

        Assert.Null(tracker.ExpireIncomingCall(Now.AddSeconds(59), TimeSpan.FromSeconds(60)));
        Assert.Equal(ChannelId, tracker.ExpireIncomingCall(Now.AddSeconds(60), TimeSpan.FromSeconds(60)));
        Assert.Null(tracker.IncomingCall);
    }

    [Fact]
    public void SelfIsMarkedAndListedFirst()
    {
        var (tracker, _) = Create();

        tracker.SetCall(Channel(Friend, Self));

        var participants = tracker.Snapshot().State.Call!.Participants;
        Assert.True(participants[0].IsSelf);
        Assert.Equal(Self.Id, participants[0].User.Id);
        Assert.False(participants[1].IsSelf);
    }

    [Fact]
    public void ADisconnectClearsEverythingThatCannotBeKnown()
    {
        var (tracker, _) = Create();
        tracker.SetVoiceSettings(new VoiceSettingsDto(true, true));
        tracker.SetConnectionState("VOICE_CONNECTED");
        tracker.SetCall(Channel(Self, Friend));
        tracker.RaiseIncomingCall(new IncomingCallDto("42", Friend, Now));

        tracker.ResetForDisconnect(DiscordClientStates.NotRunning);

        var state = tracker.Snapshot().State;
        Assert.Null(state.Call);
        Assert.Null(state.VoiceSettings);
        Assert.Null(state.ConnectionState);
        Assert.Null(state.IncomingCall);
        Assert.Equal(DiscordClientStates.NotRunning, state.Status.Discord);
    }

    [Fact]
    public void UserVoiceSettingsResponsesUpdateTheParticipant()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel(Self, Friend));

        tracker.ApplyUserVoiceSettings(Friend.Id, 150, true);

        var friend = tracker.Snapshot().State.Call!.Participants.Single(p => p.User.Id == Friend.Id);
        Assert.Equal(150, friend.Volume);
        Assert.True(friend.Muted);
    }

    private static MessageNotificationDto Message(string id) =>
        new(id, ChannelId, null, Friend, "Friend", "hi", Array.Empty<MessageMediaDto>(), Now);

    [Fact]
    public void NotificationsAreKeptMostRecentFirstAndCapped()
    {
        var (tracker, sink) = Create();

        for (var i = 1; i <= AgentProtocol.MaxNotifications + 2; i++)
        {
            Assert.True(tracker.AddNotification(Message(i.ToString())));
        }

        var kept = tracker.Snapshot().State.Notifications!;
        Assert.Equal(AgentProtocol.MaxNotifications, kept.Count);
        Assert.Equal("7", kept[0].MessageId);
        Assert.Equal("3", kept[^1].MessageId);
        Assert.Equal(AgentProtocol.MaxNotifications + 2, sink.Messages.OfType<NotificationEvent>().Count());
    }

    [Fact]
    public void ARepeatedNotificationIsDroppedAndSurvivesADisconnect()
    {
        var (tracker, sink) = Create();

        Assert.True(tracker.AddNotification(Message("1")));
        Assert.False(tracker.AddNotification(Message("1")));
        tracker.ResetForDisconnect(DiscordClientStates.NotRunning);

        Assert.Single(sink.Messages.OfType<NotificationEvent>());
        Assert.Single(tracker.Snapshot().State.Notifications!);
    }

    [Fact]
    public void AGifAttachedLaterFillsInItsNotification()
    {
        var (tracker, sink) = Create();
        tracker.AddNotification(Message("1"));
        tracker.AddNotification(Message("2"));
        var gif = new MessageMediaDto("video", "https://images-ext-1.discordapp.net/external/y/cat.mp4", null, 498, 280, false);

        Assert.True(tracker.FillNotificationMedia("1", new[] { gif }));

        var kept = tracker.Snapshot().State.Notifications!;
        Assert.Equal(new[] { "2", "1" }, kept.Select(n => n.MessageId));
        Assert.Equal(gif, Assert.Single(kept[1].Media));
        Assert.Equal(gif, Assert.Single(sink.Messages.OfType<NotificationEvent>().Last().Notification.Media));
    }

    [Fact]
    public void MediaIsOnlyFilledInOnceAndOnlyForKnownMessages()
    {
        var (tracker, sink) = Create();
        tracker.AddNotification(Message("1"));
        var gif = new MessageMediaDto("video", "https://images-ext-1.discordapp.net/external/y/cat.mp4", null, null, null, false);

        Assert.True(tracker.FillNotificationMedia("1", new[] { gif }));
        Assert.False(tracker.FillNotificationMedia("1", new[] { gif }));
        Assert.False(tracker.FillNotificationMedia("99", new[] { gif }));
        Assert.False(tracker.FillNotificationMedia("1", Array.Empty<MessageMediaDto>()));

        Assert.Equal(2, sink.Messages.OfType<NotificationEvent>().Count());
    }

    private sealed class RecordingSink : IAgentEventSink
    {
        public List<AgentMessage> Messages { get; } = new();

        public void Publish(AgentMessage message) => Messages.Add(message);
    }
}
