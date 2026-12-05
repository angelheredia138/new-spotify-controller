using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Discord;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// The store is where audit P1-8 is enforced for Discord: a late frame must never
/// overwrite fresher state, and a dropped link must never look live.
/// </summary>
public class AgentStateStoreTests
{
    private const string Instance = "agent-1";
    private static readonly DiscordUserDto Self = new("1", "self", "Self", null);
    private static readonly DiscordUserDto Friend = new("2", "friend", "Friend", null);

    private static AgentStateStore CreateConnectedStore()
    {
        var store = new AgentStateStore(Options.Create(new DiscordAgentOptions { Enabled = true }));
        store.SetLink(DiscordAgentLinkState.Connected);
        return store;
    }

    private static AgentStateDto ReadyState(bool mute = false) => new(
        new AgentStatusDto("ready", Self),
        new VoiceSettingsDto(mute, false),
        "VOICE_CONNECTED",
        new CallDto("100", 1, null, null, new[]
        {
            new ParticipantDto(Self, true, 100, false, false, false, false),
            new ParticipantDto(Friend, false, 100, false, false, false, false)
        }),
        null);

    [Fact]
    public void OngoingCallsAreReplacedWholeAndARingCarriesItsGroupName()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));

        store.Apply(new OngoingCallsEvent(6, new[] { new OngoingCallDto("200", 3, "PI Test", new[] { Friend }) }));
        store.Apply(new IncomingCallEvent(7, new IncomingCallDto("300", Friend, DateTimeOffset.UnixEpoch, 3, "Other group")));

        var state = store.GetDiscordState();
        var ongoing = Assert.Single(state.OngoingCalls);
        Assert.Equal("PI Test", ongoing.Name);
        Assert.Equal(Friend.Id, Assert.Single(ongoing.Participants).Id);
        Assert.Equal(3, state.IncomingCall!.ChannelType);
        Assert.Equal("Other group", state.IncomingCall.ChannelName);

        store.Apply(new OngoingCallsEvent(8, Array.Empty<OngoingCallDto>()));
        Assert.Empty(store.GetDiscordState().OngoingCalls);
    }

    [Fact]
    public void ALostLinkDropsOngoingCallsAndAnOldAgentSendsNone()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState() with
        {
            OngoingCalls = new[] { new OngoingCallDto("200", 3, null, new[] { Friend }) }
        }));
        Assert.Single(store.GetDiscordState().OngoingCalls);

        store.SetLink(DiscordAgentLinkState.Lost);
        Assert.Empty(store.GetDiscordState().OngoingCalls);

        // An agent built before ongoing calls existed leaves the field out.
        var fresh = CreateConnectedStore();
        fresh.Apply(new SnapshotMessage(Instance, 5, ReadyState()));
        Assert.Empty(fresh.GetDiscordState().OngoingCalls);
    }

    [Fact]
    public void AStateIsStaleUntilTheFirstSnapshotArrives()
    {
        var store = CreateConnectedStore();
        Assert.True(store.GetDiscordState().IsStale);

        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));

        var state = store.GetDiscordState();
        Assert.False(state.IsStale);
        Assert.Equal(DiscordClientState.Ready, state.Agent.Discord);
        Assert.Equal(DiscordConnectionState.VoiceConnected, state.ConnectionState);
        Assert.Equal(2, state.Call!.Participants.Count);
    }

    [Fact]
    public void EventsAtOrBelowTheLastSeqAreDiscarded()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));

        Assert.Equal(ApplyResult.Applied, store.Apply(new VoiceSettingsEvent(6, new VoiceSettingsDto(true, false))));
        Assert.Equal(ApplyResult.Ignored, store.Apply(new VoiceSettingsEvent(6, new VoiceSettingsDto(false, false))));
        Assert.Equal(ApplyResult.Ignored, store.Apply(new VoiceSettingsEvent(4, new VoiceSettingsDto(false, false))));

        Assert.True(store.GetDiscordState().SelfMute);
    }

    [Fact]
    public void ALateSnapshotCannotOverwriteNewerEvents()
    {
        // The getState response from a resync can arrive after events newer than it.
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));
        store.Apply(new VoiceSettingsEvent(6, new VoiceSettingsDto(true, false)));

        Assert.Equal(ApplyResult.Ignored, store.Apply(new SnapshotMessage(Instance, 5, ReadyState(mute: false))));

        Assert.True(store.GetDiscordState().SelfMute);
    }

    [Fact]
    public void ARestartedAgentsSnapshotIsAcceptedDespiteALowerSeq()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 500, ReadyState()));

        Assert.Equal(ApplyResult.Applied, store.Apply(new SnapshotMessage("agent-2", 3, ReadyState(mute: true))));
        Assert.Equal(ApplyResult.Applied, store.Apply(new VoiceSettingsEvent(4, new VoiceSettingsDto(false, false))));
    }

    [Fact]
    public void AnEventBeforeAnySnapshotRequestsAResync()
    {
        var store = CreateConnectedStore();

        Assert.Equal(ApplyResult.ResyncRequired, store.Apply(new VoiceSettingsEvent(1, new VoiceSettingsDto(true, false))));
        Assert.Null(store.GetDiscordState().SelfMute);
    }

    [Fact]
    public void ASeqGapIsAppliedButRequestsAResync()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));

        Assert.Equal(ApplyResult.ResyncRequired, store.Apply(new VoiceSettingsEvent(9, new VoiceSettingsDto(true, false))));
        Assert.True(store.GetDiscordState().SelfMute);
    }

    [Fact]
    public void SpeakingUpdatesOnlyThatParticipant()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));

        store.Apply(new SpeakingEvent(6, Friend.Id, true));

        var participants = store.GetDiscordState().Call!.Participants;
        Assert.True(participants.Single(p => p.User.Id == Friend.Id).IsSpeaking);
        Assert.False(participants.Single(p => p.User.Id == Self.Id).IsSpeaking);
    }

    [Fact]
    public void AnEndedRingClearsOnlyTheMatchingChannel()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState() with { Call = null }));
        store.Apply(new IncomingCallEvent(6, new IncomingCallDto("200", Friend, DateTimeOffset.UnixEpoch)));

        store.Apply(new IncomingCallEndedEvent(7, "999", "timeout"));
        Assert.NotNull(store.GetDiscordState().IncomingCall);

        store.Apply(new IncomingCallEndedEvent(8, "200", "callerLeft"));
        Assert.Null(store.GetDiscordState().IncomingCall);
    }

    [Fact]
    public void ALostLinkKeepsTheLastStateButMarksItStaleAndDropsWhatCannotBeTrusted()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState() with
        {
            IncomingCall = new IncomingCallDto("300", Friend, DateTimeOffset.UnixEpoch)
        }));
        store.Apply(new SpeakingEvent(6, Friend.Id, true));

        store.SetLink(DiscordAgentLinkState.Lost);

        var state = store.GetDiscordState();
        Assert.True(state.IsStale);
        Assert.Equal(DiscordAgentLinkState.Lost, state.Agent.Link);
        Assert.Equal(DiscordClientState.Unknown, state.Agent.Discord);
        Assert.Null(state.IncomingCall);
        Assert.All(state.Call!.Participants, p => Assert.False(p.IsSpeaking));
        Assert.False(state.SelfMute);
    }

    [Fact]
    public void AReconnectedLinkIsStaleUntilItsSnapshot()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));
        store.SetLink(DiscordAgentLinkState.Lost);

        store.SetLink(DiscordAgentLinkState.Connected);
        Assert.True(store.GetDiscordState().IsStale);

        store.Apply(new SnapshotMessage(Instance, 6, ReadyState()));
        Assert.False(store.GetDiscordState().IsStale);
    }

    [Fact]
    public void ADisabledStoreSaysSo()
    {
        var store = new AgentStateStore(Options.Create(new DiscordAgentOptions { Enabled = false }));

        Assert.Equal(DiscordAgentLinkState.Disabled, store.GetDiscordState().Agent.Link);
    }

    [Fact]
    public async Task SubscribersGetTheCurrentStateAtOnceAndOnlyTheLatestAfterward()
    {
        var store = CreateConnectedStore();
        using var subscription = store.Subscribe();
        Assert.True((await subscription.Updates.ReadAsync()).IsStale);

        store.Apply(new SnapshotMessage(Instance, 1, ReadyState()));
        store.Apply(new VoiceSettingsEvent(2, new VoiceSettingsDto(true, false)));
        store.Apply(new VoiceSettingsEvent(3, new VoiceSettingsDto(true, true)));

        var latest = await subscription.Updates.ReadAsync();
        Assert.True(latest.SelfDeaf);
        Assert.False(subscription.Updates.TryRead(out _));
    }

    private static MessageNotificationDto Message(string id, params MessageMediaDto[] media) =>
        new(id, "200", null, Friend, "Friend (PI Test)", "hello", media, DateTimeOffset.UnixEpoch);

    [Fact]
    public void NotificationsJoinTheFrontAndAreCapped()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState() with { Notifications = new[] { Message("a") } }));

        var gif = new MessageMediaDto("video", "https://media.discordapp.net/x.mp4", "https://media.discordapp.net/x.png", 498, 280, false);
        store.Apply(new NotificationEvent(6, Message("b", gif)));

        var state = store.GetDiscordState();
        Assert.Equal(new[] { "b", "a" }, state.Notifications.Select(n => n.Id));
        var media = Assert.Single(state.Notifications[0].Media);
        Assert.Equal("video", media.Kind);
        Assert.Equal("https://media.discordapp.net/x.png", media.PosterUrl);
        Assert.Equal("Friend (PI Test)", state.Notifications[0].Title);
        Assert.Equal(Friend.Id, state.Notifications[0].Author.Id);

        for (var seq = 7; seq < 7 + AgentProtocol.MaxNotifications; seq++)
        {
            store.Apply(new NotificationEvent(seq, Message($"n{seq}")));
        }

        Assert.Equal(AgentProtocol.MaxNotifications, store.GetDiscordState().Notifications.Count);
        Assert.Equal($"n{6 + AgentProtocol.MaxNotifications}", store.GetDiscordState().Notifications[0].Id);
    }

    [Fact]
    public void AnOldAgentSendsNoNotifications()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 5, ReadyState()));

        Assert.Empty(store.GetDiscordState().Notifications);
    }

    [Theory]
    [InlineData("VOICE_CONNECTED", DiscordConnectionState.VoiceConnected)]
    [InlineData("AWAITING_ENDPOINT", DiscordConnectionState.AwaitingEndpoint)]
    [InlineData("DISCONNECTED", DiscordConnectionState.Disconnected)]
    [InlineData("SOMETHING_NEW", DiscordConnectionState.Unknown)]
    [InlineData(null, DiscordConnectionState.Unknown)]
    public void ParsesDiscordConnectionStates(string? raw, DiscordConnectionState expected)
    {
        Assert.Equal(expected, AgentStateStore.ParseConnectionState(raw));
    }
}
