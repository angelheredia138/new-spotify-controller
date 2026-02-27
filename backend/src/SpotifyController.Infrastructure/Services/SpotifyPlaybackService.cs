using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpotifyController.Core.Constants;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Implements Spotify playback control operations using a typed HttpClient.
/// </summary>
public class SpotifyPlaybackService : ISpotifyPlaybackService
{
    private readonly HttpClient HttpClient;
    private readonly ILogger<SpotifyPlaybackService> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SpotifyPlaybackService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client injected via typed client registration.</param>
    /// <param name="logger">The logger instance.</param>
    public SpotifyPlaybackService(HttpClient httpClient, ILogger<SpotifyPlaybackService> logger)
    {
        HttpClient = httpClient;
        Logger = logger;
    }

    /// <inheritdoc />
    public async Task PlayAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Resuming playback");
        var request = CreateRequest(HttpMethod.Put, SpotifyConstants.PlayUrl, accessToken, withEmptyBody: true);
        await SendCommandAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public async Task PauseAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Pausing playback");
        var request = CreateRequest(HttpMethod.Put, SpotifyConstants.PauseUrl, accessToken, withEmptyBody: true);
        await SendCommandAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public async Task SkipNextAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Skipping to next track");
        var request = CreateRequest(HttpMethod.Post, SpotifyConstants.NextUrl, accessToken, withEmptyBody: true);
        await SendCommandAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public async Task SkipPreviousAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Skipping to previous track");
        var request = CreateRequest(HttpMethod.Post, SpotifyConstants.PreviousUrl, accessToken, withEmptyBody: true);
        await SendCommandAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public async Task SeekAsync(string accessToken, int positionMs, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Seeking to position {PositionMs}ms", positionMs);
        var url = $"{SpotifyConstants.SeekUrl}?position_ms={positionMs}";
        var request = CreateRequest(HttpMethod.Put, url, accessToken, withEmptyBody: true);
        await SendCommandAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public async Task SetVolumeAsync(string accessToken, int volumePercent, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Setting volume to {VolumePercent}%", volumePercent);
        var url = $"{SpotifyConstants.VolumeUrl}?volume_percent={volumePercent}";
        var request = CreateRequest(HttpMethod.Put, url, accessToken, withEmptyBody: true);
        await SendCommandAsync(request, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ShuffleToggleResponse> ToggleShuffleAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Toggling shuffle mode");

        // Step 1: Get current playback state to read shuffle_state.
        var stateRequest = CreateRequest(HttpMethod.Get, SpotifyConstants.PlayerUrl, accessToken);
        var stateResponse = await HttpClient.SendAsync(stateRequest, cancellationToken);
        CheckRateLimit(stateResponse);

        if (!stateResponse.IsSuccessStatusCode)
        {
            var errorBody = await stateResponse.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Failed to get playback state for shuffle toggle: {StatusCode} - {Body}", stateResponse.StatusCode, errorBody);
            throw new HttpRequestException($"Failed to get playback state: {stateResponse.StatusCode}");
        }

        var json = await stateResponse.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        var currentShuffle = json.GetProperty("shuffle_state").GetBoolean();
        var newShuffle = !currentShuffle;

        // Step 2: Set the inverted shuffle state.
        var shuffleUrl = $"{SpotifyConstants.ShuffleUrl}?state={newShuffle.ToString().ToLowerInvariant()}";
        var shuffleRequest = CreateRequest(HttpMethod.Put, shuffleUrl, accessToken, withEmptyBody: true);
        await SendCommandAsync(shuffleRequest, cancellationToken);

        Logger.LogInformation("Shuffle toggled from {Old} to {New}", currentShuffle, newShuffle);
        return new ShuffleToggleResponse { NewShuffleState = newShuffle };
    }

    /// <inheritdoc />
    public async Task RestartAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Restarting current track");
        await SeekAsync(accessToken, 0, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<PlaybackStateResponse?> GetPlaybackStateAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Getting playback state");
        var request = CreateRequest(HttpMethod.Get, SpotifyConstants.PlayerUrl, accessToken);
        var response = await HttpClient.SendAsync(request, cancellationToken);
        CheckRateLimit(response);

        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Failed to get playback state: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Failed to get playback state: {response.StatusCode}");
        }

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        return ParsePlaybackState(json);
    }

    /// <inheritdoc />
    public async Task<CurrentTrackResponse?> GetCurrentlyPlayingAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Getting currently playing track");
        var request = CreateRequest(HttpMethod.Get, SpotifyConstants.CurrentlyPlayingUrl, accessToken);
        var response = await HttpClient.SendAsync(request, cancellationToken);
        CheckRateLimit(response);

        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Failed to get currently playing: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Failed to get currently playing: {response.StatusCode}");
        }

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        var track = ParseCurrentTrack(json);

        if (track == null)
        {
            return null;
        }

        // Fetch artist image via secondary API call.
        track.ArtistImageUrl = await FetchArtistImageAsync(json, accessToken, cancellationToken);

        return track;
    }

    /// <inheritdoc />
    public async Task<DeviceListResponse> GetDevicesAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Getting available devices");
        var request = CreateRequest(HttpMethod.Get, SpotifyConstants.DevicesUrl, accessToken);
        var response = await HttpClient.SendAsync(request, cancellationToken);
        CheckRateLimit(response);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Failed to get devices: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Failed to get devices: {response.StatusCode}");
        }

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        var devices = new List<DeviceResponse>();

        if (json.TryGetProperty("devices", out var devicesArray))
        {
            foreach (var device in devicesArray.EnumerateArray())
            {
                devices.Add(new DeviceResponse
                {
                    Id = device.TryGetProperty("id", out var id) ? id.GetString() : null,
                    Name = device.GetProperty("name").GetString() ?? string.Empty,
                    Type = device.GetProperty("type").GetString() ?? string.Empty,
                    IsActive = device.GetProperty("is_active").GetBoolean(),
                    VolumePercent = device.TryGetProperty("volume_percent", out var vol) && vol.ValueKind != JsonValueKind.Null
                        ? vol.GetInt32() : 0
                });
            }
        }

        return new DeviceListResponse { Devices = devices };
    }

    /// <summary>
    /// Creates an HttpRequestMessage with bearer auth and optional empty JSON body for PUT/POST.
    /// </summary>
    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string accessToken, bool withEmptyBody = false)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (withEmptyBody && (method == HttpMethod.Put || method == HttpMethod.Post))
        {
            request.Content = new StringContent(string.Empty, System.Text.Encoding.UTF8, "application/json");
        }

        return request;
    }

    /// <summary>
    /// Sends a command request and handles common response patterns (204, errors, rate limits).
    /// </summary>
    private async Task SendCommandAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await HttpClient.SendAsync(request, cancellationToken);
        CheckRateLimit(response);

        if (response.StatusCode == HttpStatusCode.NoContent || response.IsSuccessStatusCode)
        {
            return;
        }

        var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
        Logger.LogError("Spotify command failed: {StatusCode} - {Body}", response.StatusCode, errorBody);
        throw new HttpRequestException($"Spotify command failed: {response.StatusCode}");
    }

    /// <summary>
    /// Checks if the response is a 429 rate limit and throws <see cref="SpotifyRateLimitException"/> if so.
    /// </summary>
    private static void CheckRateLimit(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retryAfter = response.Headers.RetryAfter?.Delta?.Seconds ?? 1;
            throw new SpotifyRateLimitException((int)retryAfter);
        }
    }

    /// <summary>
    /// Parses a Spotify player state JSON response into a <see cref="PlaybackStateResponse"/>.
    /// </summary>
    private static PlaybackStateResponse ParsePlaybackState(JsonElement json)
    {
        var state = new PlaybackStateResponse
        {
            IsPlaying = json.GetProperty("is_playing").GetBoolean(),
            ShuffleState = json.GetProperty("shuffle_state").GetBoolean(),
            RepeatState = json.GetProperty("repeat_state").GetString() ?? string.Empty,
            ProgressMs = json.TryGetProperty("progress_ms", out var progress) && progress.ValueKind != JsonValueKind.Null
                ? progress.GetInt32() : 0
        };

        // Extract duration from item if present.
        if (json.TryGetProperty("item", out var item) && item.ValueKind != JsonValueKind.Null)
        {
            state.DurationMs = item.TryGetProperty("duration_ms", out var duration) ? duration.GetInt32() : 0;
        }

        // Extract context URI.
        if (json.TryGetProperty("context", out var context) && context.ValueKind != JsonValueKind.Null)
        {
            state.ContextUri = context.TryGetProperty("uri", out var uri) ? uri.GetString() : null;
        }

        // Extract device info.
        if (json.TryGetProperty("device", out var device) && device.ValueKind != JsonValueKind.Null)
        {
            state.Device = new DeviceResponse
            {
                Id = device.TryGetProperty("id", out var id) ? id.GetString() : null,
                Name = device.GetProperty("name").GetString() ?? string.Empty,
                Type = device.GetProperty("type").GetString() ?? string.Empty,
                IsActive = device.GetProperty("is_active").GetBoolean(),
                VolumePercent = device.TryGetProperty("volume_percent", out var vol) && vol.ValueKind != JsonValueKind.Null
                    ? vol.GetInt32() : 0
            };
        }

        return state;
    }

    /// <summary>
    /// Parses a Spotify currently-playing JSON response into a <see cref="CurrentTrackResponse"/>.
    /// </summary>
    private static CurrentTrackResponse? ParseCurrentTrack(JsonElement json)
    {
        if (!json.TryGetProperty("item", out var item) || item.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var track = new CurrentTrackResponse
        {
            Title = item.GetProperty("name").GetString() ?? string.Empty,
            TrackId = item.GetProperty("id").GetString() ?? string.Empty,
            DurationMs = item.GetProperty("duration_ms").GetInt32(),
            ProgressMs = json.TryGetProperty("progress_ms", out var progress) && progress.ValueKind != JsonValueKind.Null
                ? progress.GetInt32() : 0
        };

        // Extract primary artist name.
        if (item.TryGetProperty("artists", out var artists) && artists.GetArrayLength() > 0)
        {
            track.Artist = artists[0].GetProperty("name").GetString() ?? string.Empty;
        }

        // Extract album image.
        if (item.TryGetProperty("album", out var album) &&
            album.TryGetProperty("images", out var images) && images.GetArrayLength() > 0)
        {
            track.AlbumImageUrl = images[0].GetProperty("url").GetString();
        }

        return track;
    }

    /// <summary>
    /// Fetches the artist profile image from the Spotify Artists API.
    /// Extracts the artist ID from the currently-playing JSON response.
    /// </summary>
    private async Task<string?> FetchArtistImageAsync(JsonElement json, string accessToken, CancellationToken cancellationToken)
    {
        try
        {
            if (!json.TryGetProperty("item", out var item) || item.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (!item.TryGetProperty("artists", out var artists) || artists.GetArrayLength() == 0)
            {
                return null;
            }

            var artistId = artists[0].GetProperty("id").GetString();
            if (string.IsNullOrEmpty(artistId))
            {
                return null;
            }

            var url = $"{SpotifyConstants.ArtistBaseUrl}/{artistId}";
            var request = CreateRequest(HttpMethod.Get, url, accessToken);
            var response = await HttpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                Logger.LogWarning("Failed to fetch artist image: {StatusCode}", response.StatusCode);
                return null;
            }

            var artistJson = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);

            if (artistJson.TryGetProperty("images", out var artistImages) && artistImages.GetArrayLength() > 0)
            {
                return artistImages[0].GetProperty("url").GetString();
            }

            return null;
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Failed to fetch artist image — continuing without it");
            return null;
        }
    }
}
