using DiscordAgent.Models;
using DiscordAgent.Rpc;
using DiscordAgent.State;

namespace DiscordAgent.Tests;

/// <summary>
/// Discord tells third-party apps nothing when someone rings the user back into a call
/// that is already going (verified live, 2026-11-27). The tracker's answer is to keep
/// the calls the user left, missed or ignored, for as long as anyone is in them, so the
/// Pi can offer a way back in.
/// </summary>
public class OngoingCallsTests
{
    private const string Group = "1576063034764304554";
    private static readonly DiscordUserDto Self = new("1", "self", "Self", null);
    private static readonly DiscordUserDto Phone = new("2", "testingforpibot", "testingforpibot", null);
    private static readonly DiscordUserDto Laptop = new("3", "testpibot2", "testpibot2", null);
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static (CallStateTracker Tracker, List<AgentMessage> Messages) Create()
    {
        var sink = new Sink();
        var tracker = new CallStateTracker(sink);
        tracker.SetStatus(DiscordClientStates.Ready, Self);
        sink.Messages.Clear();
        return (tracker, sink.Messages);
    }

    private static SelectedChannelInfo Channel(string id, int type, string? name, params DiscordUserDto[] users) =>
        new(id, type, null, name, users.Select(State).ToList());

    private static VoiceStateInfo State(DiscordUserDto user) => new(user, 100, false, false, false);

    private static IReadOnlyList<OngoingCallDto> Ongoing(CallStateTracker tracker) =>
        tracker.Snapshot().State.OngoingCalls ?? Array.Empty<OngoingCallDto>();

    [Fact]
    public void LeavingAGroupCallOthersAreStillInKeepsIt()
    {
        var (tracker, messages) = Create();
        tracker.SetCall(Channel(Group, 3, "PI Test", Self, Phone, Laptop));

        tracker.SetCall(null);

        var call = Assert.Single(Ongoing(tracker));
        Assert.Equal(Group, call.ChannelId);
        Assert.Equal("PI Test", call.Name);
        Assert.Equal(new[] { Phone.Id, Laptop.Id }, call.Participants.Select(p => p.Id).Order());
        Assert.Single(messages.OfType<OngoingCallsEvent>(), e => e.Calls.Count == 1);
    }

    [Fact]
    public void LeavingWhenNobodyElseIsInItKeepsNothing()
    {
        var (tracker, messages) = Create();
        tracker.SetCall(Channel(Group, 3, null, Self));

        tracker.SetCall(null);

        Assert.Empty(Ongoing(tracker));
        Assert.Empty(messages.OfType<OngoingCallsEvent>());
    }

    [Fact]
    public void ServerVoiceChannelsAreNotKept()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel("42", 2, "General", Self, Phone));

        tracker.SetCall(null);

        Assert.Empty(Ongoing(tracker));
    }

    [Fact]
    public void TheLastPersonLeavingEndsIt()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel(Group, 3, null, Self, Phone, Laptop));
        tracker.SetCall(null);

        Assert.False(tracker.RemoveOtherCallParticipant(Group, Phone.Id));
        Assert.Single(Ongoing(tracker));
        Assert.True(tracker.RemoveOtherCallParticipant(Group, Laptop.Id));

        Assert.Empty(Ongoing(tracker));
        Assert.Empty(tracker.OtherCallChannelIds);
    }

    [Fact]
    public void TheUserLeavingTheirOwnVoiceStateIsIgnored()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel(Group, 3, null, Self, Phone));
        tracker.SetCall(null);

        // Discord reports the user's own VOICE_STATE_DELETE about 100 ms after leaving.
        Assert.False(tracker.RemoveOtherCallParticipant(Group, Self.Id));
        Assert.Single(Ongoing(tracker));
    }

    [Fact]
    public void RejoiningRemovesIt()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel(Group, 3, null, Self, Phone));
        tracker.SetCall(null);

        tracker.SetCall(Channel(Group, 3, null, Self, Phone));

        Assert.Empty(Ongoing(tracker));
    }

    [Fact]
    public void ARingIsShownOnItsOwnScreenThenKeptOnceItStopsWhileTheCallGoesOn()
    {
        var (tracker, _) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto(Group, Laptop, Now));

        Assert.Empty(Ongoing(tracker));

        tracker.ExpireIncomingCall(Now.AddMinutes(2), TimeSpan.FromSeconds(60));

        var call = Assert.Single(Ongoing(tracker));
        Assert.Equal(Laptop.Id, Assert.Single(call.Participants).Id);
    }

    [Fact]
    public void AnIgnoredRingIsKeptToo()
    {
        var (tracker, _) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto(Group, Laptop, Now));

        tracker.EndIncomingCall(IncomingCallEndReasons.Dismissed, Group);

        Assert.Single(Ongoing(tracker));
    }

    [Fact]
    public void ReadingTheRingingChannelNamesTheGroupOnTheRing()
    {
        var (tracker, messages) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto(Group, Laptop, Now));

        tracker.ApplyOtherChannel(Channel(Group, 3, "PI Test", Laptop, Phone));

        var ring = messages.OfType<IncomingCallEvent>().Last().Call;
        Assert.Equal(3, ring.ChannelType);
        Assert.Equal("PI Test", ring.ChannelName);
        Assert.Equal(Now, ring.ReceivedAt);
        Assert.Equal("PI Test", tracker.IncomingCall!.ChannelName);
    }

    [Fact]
    public void AGroupRingEndsOnlyWhenEveryoneHasLeft()
    {
        var (tracker, messages) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto(Group, Laptop, Now));
        tracker.ApplyOtherChannel(Channel(Group, 3, null, Laptop, Phone));

        // The caller leaving a group call that someone else answered: still going.
        tracker.RemoveOtherCallParticipant(Group, Laptop.Id);
        Assert.NotNull(tracker.IncomingCall);

        tracker.RemoveOtherCallParticipant(Group, Phone.Id);
        Assert.Null(tracker.IncomingCall);
        Assert.Equal(IncomingCallEndReasons.CallerLeft, messages.OfType<IncomingCallEndedEvent>().Single().Reason);
    }

    [Fact]
    public void ADmRingEndsWhenTheCallerHangsUp()
    {
        var (tracker, _) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto("669304081109745703", Phone, Now));

        Assert.True(tracker.RemoveOtherCallParticipant("669304081109745703", Phone.Id));
        Assert.Null(tracker.IncomingCall);
        Assert.Empty(Ongoing(tracker));
    }

    [Fact]
    public void AnEmptyChannelReadDuringARingKeepsTheCaller()
    {
        var (tracker, _) = Create();
        tracker.RaiseIncomingCall(new IncomingCallDto(Group, Laptop, Now));

        tracker.ApplyOtherChannel(Channel(Group, 3, null));

        Assert.Contains(Group, tracker.OtherCallChannelIds);
    }

    [Fact]
    public void JoinersAreAddedAndRepeatsEmitNothing()
    {
        var (tracker, messages) = Create();
        tracker.SetCall(Channel(Group, 3, null, Self, Phone));
        tracker.SetCall(null);
        messages.Clear();

        tracker.UpsertOtherCallParticipant(Group, State(Laptop));
        tracker.UpsertOtherCallParticipant(Group, State(Laptop));

        Assert.Single(messages.OfType<OngoingCallsEvent>());
        Assert.Equal(2, Ongoing(tracker).Single().Participants.Count);
    }

    [Fact]
    public void AtMostFourAreKeptAndTheOldestGoesFirst()
    {
        var (tracker, _) = Create();
        for (var i = 0; i < CallStateTracker.MaxOtherCalls + 1; i++)
        {
            tracker.SetCall(Channel($"10{i}", 3, null, Self, Phone));
            tracker.SetCall(null);
        }

        var ids = Ongoing(tracker).Select(c => c.ChannelId).ToList();
        Assert.Equal(CallStateTracker.MaxOtherCalls, ids.Count);
        Assert.Equal("104", ids[0]);
        Assert.DoesNotContain("100", ids);
    }

    [Fact]
    public void ADisconnectForgetsThem()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel(Group, 3, null, Self, Phone));
        tracker.SetCall(null);

        tracker.ResetForDisconnect(DiscordClientStates.NotRunning);

        Assert.Empty(Ongoing(tracker));
        Assert.Empty(tracker.OtherCallChannelIds);
    }

    [Fact]
    public void ACallThatCannotBeWatchedIsForgottenButARingIsKept()
    {
        var (tracker, _) = Create();
        tracker.SetCall(Channel(Group, 3, null, Self, Phone));
        tracker.SetCall(null);
        tracker.RaiseIncomingCall(new IncomingCallDto("669304081109745703", Laptop, Now));

        tracker.ForgetOtherCall(Group);
        tracker.ForgetOtherCall("669304081109745703");

        Assert.Equal(new[] { "669304081109745703" }, tracker.OtherCallChannelIds);
    }

    private sealed class Sink : IAgentEventSink
    {
        public List<AgentMessage> Messages { get; } = new();

        public void Publish(AgentMessage message) => Messages.Add(message);
    }
}
