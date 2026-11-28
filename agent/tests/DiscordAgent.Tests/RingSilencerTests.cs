using DiscordAgent.Audio;
using DiscordAgent.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace DiscordAgent.Tests;

/// <summary>
/// "Ignore" mutes Discord on the PC while a ring it can't stop is ringing. The rules
/// that matter: put back only what it muted, put it back whenever sound matters again,
/// and survive a crash in between.
/// </summary>
public sealed class RingSilencerTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly string Directory = Path.Combine(Path.GetTempPath(), "ring-silencer-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (System.IO.Directory.Exists(Directory))
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }

    private RingSilencer Create(FakeSessions audio) =>
        new(audio, Options.Create(new AgentStorageOptions { DataDirectory = Directory }), NullLogger<RingSilencer>.Instance);

    [Fact]
    public void SilencingMutesAndRestoringUnmutesOnlyWhatItMuted()
    {
        var audio = new FakeSessions("a", "b") { AlreadyMuted = { "b" } };
        var silencer = Create(audio);

        Assert.True(silencer.Silence("1", Now.AddSeconds(30)));
        Assert.Equal(new[] { "a", "b" }, audio.Muted.Order());

        silencer.Restore("test");

        Assert.Equal(new[] { "b" }, audio.Muted);
        Assert.Null(silencer.SilencedChannel);
    }

    [Fact]
    public void ItStaysSilentUntilTheRingWouldHaveStopped()
    {
        var audio = new FakeSessions("a");
        var silencer = Create(audio);
        silencer.Silence("1", Now.AddSeconds(30));

        silencer.Tick(Now.AddSeconds(29));
        Assert.Contains("a", audio.Muted);

        silencer.Tick(Now.AddSeconds(30));
        Assert.Empty(audio.Muted);
    }

    [Fact]
    public void TheIgnoredCallEndingRestoresItOnceTheRingtoneTailHasPlayed()
    {
        var audio = new FakeSessions("a");
        var silencer = Create(audio);
        silencer.Silence("1", Now.AddSeconds(30));

        silencer.RestoreSoonFor("2", Now.AddSeconds(10));
        silencer.Tick(Now.AddSeconds(13));
        Assert.Equal("1", silencer.SilencedChannel);

        silencer.RestoreSoonFor("1", Now.AddSeconds(10));
        silencer.Tick(Now.AddSeconds(11));
        Assert.Contains("a", audio.Muted);

        silencer.Tick(Now.AddSeconds(10) + RingSilencer.RingTail);
        Assert.Null(silencer.SilencedChannel);
        Assert.Empty(audio.Muted);
    }

    [Fact]
    public void ACallEndingNearTheRingsEndNeverExtendsTheMute()
    {
        var audio = new FakeSessions("a");
        var silencer = Create(audio);
        silencer.Silence("1", Now.AddSeconds(30));

        silencer.RestoreSoonFor("1", Now.AddSeconds(29.5));
        silencer.Tick(Now.AddSeconds(30));

        Assert.Empty(audio.Muted);
    }

    [Fact]
    public void SilencingAgainExtendsWithoutMutingTwice()
    {
        var audio = new FakeSessions("a");
        var silencer = Create(audio);
        silencer.Silence("1", Now.AddSeconds(30));

        silencer.Silence("1", Now.AddSeconds(60));
        silencer.Tick(Now.AddSeconds(45));

        Assert.Equal(1, audio.MuteCalls);
        Assert.Contains("a", audio.Muted);
    }

    [Fact]
    public void AMuteLeftByACrashIsUndoneAtTheNextStart()
    {
        var audio = new FakeSessions("a", "b") { AlreadyMuted = { "b" } };
        Create(audio).Silence("1", Now.AddSeconds(30));

        // The agent dies here; a new one starts.
        Create(audio).RestoreLeftovers();

        Assert.Equal(new[] { "b" }, audio.Muted);
        Assert.False(File.Exists(Path.Combine(Directory, "silenced-sessions.json")));
    }

    [Fact]
    public void RestoringWhenNothingIsSilencedDoesNothing()
    {
        var audio = new FakeSessions("a") { AlreadyMuted = { "a" } };
        var silencer = Create(audio);

        silencer.Restore("test");
        silencer.RestoreLeftovers();

        Assert.Equal(0, audio.UnmuteCalls);
        Assert.Contains("a", audio.Muted);
    }

    [Fact]
    public void AnAudioFailureLeavesItUnsilenced()
    {
        var silencer = Create(new FakeSessions("a") { Fail = true });

        Assert.False(silencer.Silence("1", Now.AddSeconds(30)));
        Assert.Null(silencer.SilencedChannel);
    }

    [Fact]
    public void DuringACallTheCallsAudioIsSpared()
    {
        var audio = new FakeSessions("a");
        var silencer = Create(audio);

        silencer.Silence("1", Now.AddSeconds(30), inCall: true);
        Assert.True(audio.SpareCallAudio);

        silencer.Restore("test");
        silencer.Silence("2", Now.AddSeconds(30));
        Assert.False(audio.SpareCallAudio);
    }

    private sealed class FakeSessions : IDiscordAudioSessions
    {
        private readonly string[] Sessions;

        public FakeSessions(params string[] sessions)
        {
            Sessions = sessions;
        }

        public HashSet<string> AlreadyMuted { get; } = new();

        public HashSet<string> Muted => AlreadyMuted;

        public bool Fail { get; init; }

        public int MuteCalls { get; private set; }

        public int UnmuteCalls { get; private set; }

        public bool? SpareCallAudio { get; private set; }

        public IReadOnlyList<string> MuteRinging(bool spareCallAudio)
        {
            if (Fail)
            {
                throw new System.Runtime.InteropServices.COMException("no audio");
            }

            MuteCalls++;
            SpareCallAudio = spareCallAudio;
            var muted = Sessions.Where(s => !AlreadyMuted.Contains(s)).ToList();
            AlreadyMuted.UnionWith(muted);
            return muted;
        }

        public void Unmute(IReadOnlyCollection<string> keys)
        {
            UnmuteCalls++;
            AlreadyMuted.ExceptWith(keys);
        }
    }
}
