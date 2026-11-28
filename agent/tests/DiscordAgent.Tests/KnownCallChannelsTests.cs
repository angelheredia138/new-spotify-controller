using DiscordAgent.Configuration;
using DiscordAgent.State;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace DiscordAgent.Tests;

/// <summary>
/// The DM and group channels watched so a call starting is seen even while Discord is
/// focused (and sends no notification). They must survive a restart, stay bounded, and
/// never let a damaged file take the agent down.
/// </summary>
public sealed class KnownCallChannelsTests : IDisposable
{
    private readonly string Directory = Path.Combine(Path.GetTempPath(), "known-channels-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (System.IO.Directory.Exists(Directory))
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
    }

    private KnownCallChannels Create() =>
        new(Options.Create(new AgentStorageOptions { DataDirectory = Directory }), NullLogger<KnownCallChannels>.Instance);

    [Fact]
    public void RememberingMovesAChannelToTheFront()
    {
        var known = Create();

        Assert.True(known.Remember("1"));
        Assert.True(known.Remember("2"));
        Assert.False(known.Remember("1"));

        Assert.Equal(new[] { "1", "2" }, known.All);
        Assert.True(known.Contains("2"));
        Assert.False(known.Contains("3"));
    }

    [Fact]
    public void TheOldestIsDroppedPastTheLimit()
    {
        var known = Create();
        for (var i = 1; i <= KnownCallChannels.MaxChannels + 3; i++)
        {
            known.Remember(i.ToString());
        }

        Assert.Equal(KnownCallChannels.MaxChannels, known.All.Count);
        Assert.Equal((KnownCallChannels.MaxChannels + 3).ToString(), known.All[0]);
        Assert.False(known.Contains("3"));
        Assert.True(known.Contains("4"));
    }

    [Fact]
    public void ChannelsSurviveARestartAndForgettingSticks()
    {
        var first = Create();
        first.Remember("10");
        first.Remember("20");
        first.Forget("10");

        Assert.Equal(new[] { "20" }, Create().All);
    }

    [Fact]
    public void ADamagedFileStartsEmpty()
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllText(Path.Combine(Directory, "known-call-channels.json"), "{ not json");

        var known = Create();

        Assert.Empty(known.All);
        known.Remember("5");
        Assert.Equal(new[] { "5" }, Create().All);
    }

    [Fact]
    public void EntriesThatAreNotChannelIdsAreDropped()
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllText(Path.Combine(Directory, "known-call-channels.json"), """["123", "../x", "", "123", "456"]""");

        Assert.Equal(new[] { "123", "456" }, Create().All);
    }
}
