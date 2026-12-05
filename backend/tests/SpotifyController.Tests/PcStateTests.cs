using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Discord;
using SpotifyController.Infrastructure.Services;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// The PC's half of the agent state: one seq with Discord, its own view and stream, and
/// nothing shown as playing once the PC stops answering.
/// </summary>
public class PcStateStoreTests
{
    private const string Instance = "agent-1";

    private static readonly AudioStateDto Audio = new(
        new[]
        {
            new AudioOutputDto("sp", "XV240Y X1 (NVIDIA High Definition Audio)", "Speakers", true),
            new AudioOutputDto("hp", "Headphones (High Definition Audio Device)", "Headphones", false)
        },
        35,
        false);

    // A 1×1 JPEG is not needed: the store treats the artwork as opaque bytes.
    private static readonly string Artwork = Convert.ToBase64String(new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 });

    private static readonly MediaStateDto Media = new("Chrome", "A video", "A channel", null, true, true, true, false, false, Artwork);

    private static AgentStateDto EmptyState(PcStateDto? pc = null) =>
        new(new AgentStatusDto("ready", null), null, null, null, null, Pc: pc);

    private static AgentStateStore CreateConnectedStore()
    {
        var store = new AgentStateStore(Options.Create(new DiscordAgentOptions { Enabled = true }));
        store.SetLink(DiscordAgentLinkState.Connected);
        return store;
    }

    [Fact]
    public void AnOldAgentHasNoPcState()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 3, EmptyState()));

        var state = store.GetPcState();
        Assert.False(state.IsStale);
        Assert.Null(state.Audio);
        Assert.Null(state.Media);
    }

    [Fact]
    public void AudioAndMediaEventsFoldIntoThePcView()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 3, EmptyState()));

        Assert.Equal(ApplyResult.Applied, store.Apply(new AudioStateEvent(4, Audio)));
        Assert.Equal(ApplyResult.Applied, store.Apply(new MediaStateEvent(5, Media)));

        var state = store.GetPcState();
        Assert.Equal(35, state.Audio!.Volume);
        Assert.Equal(new[] { "Speakers", "Headphones" }, state.Audio.Outputs.Select(o => o.Label));
        Assert.True(state.Audio.Outputs[0].IsDefault);
        Assert.Equal("A video", state.Media!.Title);
        Assert.Equal("Chrome", state.Media.AppName);
    }

    [Fact]
    public void PcAndDiscordEventsShareTheSeqSoAGapInEitherTriggersAResync()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 3, EmptyState()));

        Assert.Equal(ApplyResult.Applied, store.Apply(new AudioStateEvent(4, Audio)));
        Assert.Equal(ApplyResult.Applied, store.Apply(new VoiceSettingsEvent(5, new VoiceSettingsDto(true, false))));
        Assert.Equal(ApplyResult.ResyncRequired, store.Apply(new MediaStateEvent(7, Media)));
        Assert.Equal(ApplyResult.Ignored, store.Apply(new AudioStateEvent(6, Audio with { Volume = 1 })));

        Assert.Equal(35, store.GetPcState().Audio!.Volume);
    }

    [Fact]
    public void ArtworkIsServedSeparatelyUnderAVersionThatFollowsThePicture()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 3, EmptyState(new PcStateDto(null, Media))));

        var url = store.GetPcState().Media!.ArtworkUrl!;
        Assert.StartsWith(AgentStateStore.ArtworkPath + "?v=", url);
        var version = url[(url.IndexOf('=') + 1)..];
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, store.GetArtwork(version));
        Assert.Null(store.GetArtwork("stale"));

        // Play/pause keeps the picture, and so the URL.
        store.Apply(new MediaStateEvent(4, Media with { IsPlaying = false }));
        Assert.Equal(url, store.GetPcState().Media!.ArtworkUrl);

        store.Apply(new MediaStateEvent(5, Media with { ArtworkJpeg = Convert.ToBase64String(new byte[] { 1, 2, 3 }) }));
        Assert.NotEqual(url, store.GetPcState().Media!.ArtworkUrl);
        Assert.Null(store.GetArtwork(version));

        store.Apply(new MediaStateEvent(6, Media with { ArtworkJpeg = null }));
        Assert.Null(store.GetPcState().Media!.ArtworkUrl);
    }

    [Fact]
    public void WhenThePcStopsAnsweringItsAudioGoesStaleAndNothingShowsAsPlaying()
    {
        var store = CreateConnectedStore();
        store.Apply(new SnapshotMessage(Instance, 3, EmptyState(new PcStateDto(Audio, Media))));

        store.SetLink(DiscordAgentLinkState.Lost);

        var state = store.GetPcState();
        Assert.True(state.IsStale);
        Assert.Equal(DiscordAgentLinkState.Lost, state.Agent.Link);
        Assert.NotNull(state.Audio);
        Assert.Null(state.Media);
    }

    [Fact]
    public async Task EachViewIsPushedOnlyWhenItsHalfChanged()
    {
        var store = CreateConnectedStore();
        IPcStateStream pcStream = store;
        using var discord = store.Subscribe();
        using var pc = pcStream.Subscribe();
        await discord.Updates.ReadAsync();
        await pc.Updates.ReadAsync();

        store.Apply(new SnapshotMessage(Instance, 3, EmptyState()));
        await discord.Updates.ReadAsync();
        await pc.Updates.ReadAsync();

        store.Apply(new AudioStateEvent(4, Audio));
        Assert.Equal(35, (await pc.Updates.ReadAsync()).Audio!.Volume);
        Assert.False(discord.Updates.TryRead(out _));

        store.Apply(new VoiceSettingsEvent(5, new VoiceSettingsDto(true, false)));
        Assert.True((await discord.Updates.ReadAsync()).SelfMute);
        Assert.False(pc.Updates.TryRead(out _));
    }

    [Fact]
    public async Task DisposingAPcSubscriptionEndsItsFeed()
    {
        IPcStateStream store = CreateConnectedStore();
        var subscription = store.Subscribe();
        await subscription.Updates.ReadAsync();

        subscription.Dispose();

        Assert.False(await subscription.Updates.WaitToReadAsync());
    }
}

/// <summary>
/// PC commands: clamped before they cross the network, and every failure worded for the
/// PC with its own kind.
/// </summary>
public class PcServiceTests
{
    private static (PcService Service, FakeSender Sender) Create(bool enabled = true)
    {
        var options = Options.Create(new DiscordAgentOptions { Enabled = enabled, AgentToken = new string('x', 32) });
        var sender = new FakeSender();
        return (new PcService(new AgentStateStore(options), sender, options), sender);
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(42, 42)]
    [InlineData(250, 100)]
    public async Task VolumeIsClampedBeforeItIsSent(int requested, int sent)
    {
        var (service, sender) = Create();

        await service.SetVolumeAsync(requested, CancellationToken.None);

        var command = Assert.Single(sender.Sent);
        Assert.Equal(AgentCommandNames.AudioSetVolume, command.Cmd);
        Assert.Equal(sent, command.Volume);
    }

    [Fact]
    public async Task SwitchingOutputSendsTheDevice()
    {
        var (service, sender) = Create();

        await service.SetOutputAsync("{0.0.0.00000000}.{abc}", CancellationToken.None);

        Assert.Equal("{0.0.0.00000000}.{abc}", Assert.Single(sender.Sent).DeviceId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("bad\nid")]
    public async Task ABlankOrControlCharacterIdNeverLeavesThePi(string id)
    {
        var (service, sender) = Create();

        var ex = await Assert.ThrowsAsync<PcCommandException>(() => service.SetOutputAsync(id, CancellationToken.None));

        Assert.Equal(PcFailureKind.BadRequest, ex.Kind);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task SessionsAreMappedFromTheResponse()
    {
        var (service, sender) = Create();
        sender.Sessions = new[] { new AudioSessionDto("spotify", "Spotify", 50, true, true) };

        var session = Assert.Single(await service.GetSessionsAsync(CancellationToken.None));

        Assert.Equal("spotify", session.Id);
        Assert.Equal(50, session.Volume);
        Assert.True(session.IsMuted);
        Assert.True(session.IsActive);
    }

    [Theory]
    [InlineData(AgentErrorCodes.NotFound, PcFailureKind.NotFound)]
    [InlineData(AgentErrorCodes.AudioUnavailable, PcFailureKind.AudioUnavailable)]
    [InlineData(AgentErrorCodes.MediaUnavailable, PcFailureKind.MediaUnavailable)]
    [InlineData(AgentErrorCodes.BadRequest, PcFailureKind.BadRequest)]
    [InlineData(AgentErrorCodes.Internal, PcFailureKind.AgentError)]
    public async Task AgentErrorsMapToTheirOwnKinds(string code, PcFailureKind kind)
    {
        var (service, sender) = Create();
        sender.Error = new AgentError(code, "nope");

        var ex = await Assert.ThrowsAsync<PcCommandException>(() => service.NextAsync(CancellationToken.None));

        Assert.Equal(kind, ex.Kind);
    }

    [Theory]
    [InlineData(DiscordFailureKind.AgentOffline, PcFailureKind.AgentOffline)]
    [InlineData(DiscordFailureKind.AgentUnreachable, PcFailureKind.AgentUnreachable)]
    [InlineData(DiscordFailureKind.Timeout, PcFailureKind.Timeout)]
    public async Task LinkFailuresAreWordedForThePc(DiscordFailureKind link, PcFailureKind kind)
    {
        var (service, sender) = Create();
        sender.Throw = new DiscordAgentException(link, "Discord words");

        var ex = await Assert.ThrowsAsync<PcCommandException>(() => service.SetMuteAsync(true, CancellationToken.None));

        Assert.Equal(kind, ex.Kind);
        Assert.DoesNotContain("Discord", ex.Message);
    }

    [Fact]
    public async Task ADisabledLinkSendsNothing()
    {
        var (service, sender) = Create(enabled: false);

        var ex = await Assert.ThrowsAsync<PcCommandException>(() => service.PlayPauseAsync(CancellationToken.None));

        Assert.Equal(PcFailureKind.Disabled, ex.Kind);
        Assert.Empty(sender.Sent);
    }

    private sealed class FakeSender : IAgentCommandSender
    {
        public List<AgentCommand> Sent { get; } = new();

        public AgentError? Error { get; set; }

        public Exception? Throw { get; set; }

        public IReadOnlyList<AudioSessionDto>? Sessions { get; set; }

        public Task<ResponseMessage> SendAsync(AgentCommand command, CancellationToken cancellationToken)
        {
            if (Throw != null)
            {
                throw Throw;
            }

            Sent.Add(command);
            return Task.FromResult(new ResponseMessage("id", Error == null, Error, Sessions: Sessions));
        }
    }
}
