using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SpotifyController.Core.Exceptions;
using SpotifyController.Infrastructure.Services;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers parsing of the payloads Spotify actually sends — including the partial ones
/// that used to throw inside the service and surface as a 500.
/// </summary>
public class SpotifyPlaybackServiceTests
{
    private const string AccessToken = "access-token";

    private static SpotifyPlaybackService CreateService(StubHttpMessageHandler handler)
    {
        return new SpotifyPlaybackService(
            handler.CreateClient(),
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<SpotifyPlaybackService>.Instance);
    }

    private const string FullTrackPayload = """
    {
      "device": { "id": "dev-1", "name": "PC", "type": "Computer", "is_active": true, "volume_percent": 55 },
      "shuffle_state": true,
      "repeat_state": "off",
      "progress_ms": 42000,
      "is_playing": true,
      "context": { "uri": "spotify:playlist:abc123", "type": "playlist" },
      "currently_playing_type": "track",
      "item": {
        "id": "track-1",
        "name": "Test Track",
        "duration_ms": 210000,
        "artists": [ { "id": "artist-1", "name": "Test Artist" } ],
        "album": { "name": "Test Album", "images": [ { "url": "https://img/album.jpg", "height": 640, "width": 640 } ] }
      }
    }
    """;

    private const string ArtistPayload = """
    { "id": "artist-1", "name": "Test Artist", "images": [ { "url": "https://img/artist.jpg" } ] }
    """;

    [Fact]
    public async Task SnapshotMapsAFullTrackPayload()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(FullTrackPayload).EnqueueJson(ArtistPayload);

        var snapshot = await CreateService(handler).GetSnapshotAsync(AccessToken, CancellationToken.None);

        Assert.NotNull(snapshot.State);
        Assert.True(snapshot.State!.IsPlaying);
        Assert.True(snapshot.State.ShuffleState);
        Assert.Equal(42000, snapshot.State.ProgressMs);
        Assert.Equal(210000, snapshot.State.DurationMs);
        Assert.Equal("spotify:playlist:abc123", snapshot.State.ContextUri);
        Assert.Equal(55, snapshot.State.Device!.VolumePercent);

        Assert.NotNull(snapshot.Track);
        Assert.Equal("Test Track", snapshot.Track!.Title);
        Assert.Equal("Test Artist", snapshot.Track.Artist);
        Assert.Equal("track-1", snapshot.Track.TrackId);
        Assert.Equal("https://img/album.jpg", snapshot.Track.AlbumImageUrl);
        Assert.Equal("https://img/artist.jpg", snapshot.Track.ArtistImageUrl);
    }

    [Fact]
    public async Task NoContentYieldsAnEmptySnapshot()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(HttpStatusCode.NoContent);

        var snapshot = await CreateService(handler).GetSnapshotAsync(AccessToken, CancellationToken.None);

        Assert.Null(snapshot.State);
        Assert.Null(snapshot.Track);
    }

    [Fact]
    public async Task AdBreakReturnsStateWithoutATrack()
    {
        // During an ad Spotify keeps reporting playback but sends no item.
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""
        {
          "device": { "id": "dev-1", "name": "PC", "type": "Computer", "is_active": true, "volume_percent": 55 },
          "shuffle_state": false,
          "repeat_state": "off",
          "progress_ms": 5000,
          "is_playing": true,
          "currently_playing_type": "ad",
          "item": null
        }
        """);

        var snapshot = await CreateService(handler).GetSnapshotAsync(AccessToken, CancellationToken.None);

        Assert.NotNull(snapshot.State);
        Assert.True(snapshot.State!.IsPlaying);
        Assert.Null(snapshot.Track);
    }

    [Fact]
    public async Task PodcastEpisodeIsMappedInsteadOfThrowing()
    {
        // Episodes carry a show rather than artists and an album.
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""
        {
          "shuffle_state": false,
          "progress_ms": 1000,
          "is_playing": true,
          "currently_playing_type": "episode",
          "item": {
            "id": "episode-1",
            "name": "Episode One",
            "duration_ms": 1800000,
            "show": { "name": "A Podcast", "images": [ { "url": "https://img/show.jpg" } ] }
          }
        }
        """);

        var snapshot = await CreateService(handler).GetSnapshotAsync(AccessToken, CancellationToken.None);

        Assert.NotNull(snapshot.Track);
        Assert.Equal("Episode One", snapshot.Track!.Title);
        Assert.Equal("A Podcast", snapshot.Track.Artist);
        Assert.Equal("https://img/show.jpg", snapshot.Track.AlbumImageUrl);
        Assert.Equal(1800000, snapshot.Track.DurationMs);
        Assert.Null(snapshot.Track.ArtistImageUrl);
    }

    [Fact]
    public async Task PayloadMissingEveryOptionalFieldDoesNotThrow()
    {
        // No is_playing, no shuffle_state, no repeat_state, no device — all of which
        // used to be read with GetProperty and would throw.
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""{ "item": null }""");

        var snapshot = await CreateService(handler).GetSnapshotAsync(AccessToken, CancellationToken.None);

        Assert.NotNull(snapshot.State);
        Assert.False(snapshot.State!.IsPlaying);
        Assert.False(snapshot.State.ShuffleState);
        Assert.Equal(0, snapshot.State.ProgressMs);
        Assert.Equal(0, snapshot.State.DurationMs);
        Assert.Null(snapshot.State.Device);
        Assert.Null(snapshot.Track);
    }

    [Fact]
    public async Task DeviceWithNullVolumeDoesNotThrow()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""
        {
          "device": { "id": null, "name": "Speaker", "type": "Speaker", "is_active": true, "volume_percent": null },
          "is_playing": false,
          "item": null
        }
        """);

        var snapshot = await CreateService(handler).GetSnapshotAsync(AccessToken, CancellationToken.None);

        Assert.Equal(0, snapshot.State!.Device!.VolumePercent);
        Assert.Null(snapshot.State.Device.Id);
    }

    [Fact]
    public async Task ArtistImageIsFetchedOnceAndThenServedFromCache()
    {
        using var handler = new StubHttpMessageHandler();
        handler
            .EnqueueJson(FullTrackPayload)
            .EnqueueJson(ArtistPayload)
            .EnqueueJson(FullTrackPayload)
            .EnqueueJson(FullTrackPayload);

        var service = CreateService(handler);

        for (var i = 0; i < 3; i++)
        {
            var snapshot = await service.GetSnapshotAsync(AccessToken, CancellationToken.None);
            Assert.Equal("https://img/artist.jpg", snapshot.Track!.ArtistImageUrl);
        }

        // Three polls: three player calls plus exactly one artist lookup.
        var artistCalls = handler.Requests.Count(r => r.RequestUri!.AbsolutePath.Contains("/artists/"));
        Assert.Equal(1, artistCalls);
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task SteadyStatePollCostsOneSpotifyRequest()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(FullTrackPayload).EnqueueJson(ArtistPayload).EnqueueJson(FullTrackPayload);

        var service = CreateService(handler);

        await service.GetSnapshotAsync(AccessToken, CancellationToken.None);
        var callsAfterWarmup = handler.Requests.Count;

        await service.GetSnapshotAsync(AccessToken, CancellationToken.None);

        Assert.Equal(1, handler.Requests.Count - callsAfterWarmup);
    }

    [Fact]
    public async Task NoActiveDeviceOnACommandIsSurfacedTyped()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            """{"error":{"status":404,"message":"Player command failed: No active device found","reason":"NO_ACTIVE_DEVICE"}}""",
            HttpStatusCode.NotFound);

        var ex = await Assert.ThrowsAsync<SpotifyApiException>(() =>
            CreateService(handler).PlayAsync(AccessToken, null, CancellationToken.None));

        Assert.True(ex.IsNoActiveDevice);
    }

    [Fact]
    public async Task CommandsForwardTheTargetDeviceId()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(HttpStatusCode.NoContent);

        await CreateService(handler).PlayAsync(AccessToken, "device-42", CancellationToken.None);

        Assert.Contains("device_id=device-42", handler.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task CommandsOmitDeviceIdWhenNoneIsGiven()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(HttpStatusCode.NoContent);

        await CreateService(handler).PlayAsync(AccessToken, null, CancellationToken.None);

        Assert.DoesNotContain("device_id", handler.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task PutCommandsSendValidJsonRatherThanAnEmptyString()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(HttpStatusCode.NoContent);

        await CreateService(handler).PauseAsync(AccessToken, null, CancellationToken.None);

        var body = await handler.Requests[0].Content!.ReadAsStringAsync();
        Assert.Equal("{}", body);
    }

    [Fact]
    public async Task DeviceListSurvivesPartialEntries()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""
        { "devices": [ { "id": "d1", "name": "PC" }, { "id": null, "is_active": false } ] }
        """);

        var devices = await CreateService(handler).GetDevicesAsync(AccessToken, CancellationToken.None);

        Assert.Equal(2, devices.Devices.Count);
        Assert.Equal("PC", devices.Devices[0].Name);
        Assert.Equal(string.Empty, devices.Devices[1].Name);
    }

    [Fact]
    public async Task TransferSendsTheDeviceIdInTheBody()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(HttpStatusCode.NoContent);

        await CreateService(handler).TransferPlaybackAsync(AccessToken, "device-42", true, CancellationToken.None);

        var body = await handler.Requests[0].Content!.ReadAsStringAsync();
        Assert.Contains("device-42", body);
        Assert.Contains("device_ids", body);
    }
}
