using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpotifyController.Core.Constants;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Implements Spotify playlist operations using a typed HttpClient.
/// </summary>
public class SpotifyPlaylistService : ISpotifyPlaylistService
{
    private readonly HttpClient HttpClient;
    private readonly ILogger<SpotifyPlaylistService> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SpotifyPlaylistService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client injected via typed client registration.</param>
    /// <param name="logger">The logger instance.</param>
    public SpotifyPlaylistService(HttpClient httpClient, ILogger<SpotifyPlaylistService> logger)
    {
        HttpClient = httpClient;
        Logger = logger;
    }

    /// <inheritdoc />
    public async Task<PlaylistListResponse> GetUserPlaylistsAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Getting user playlists");

        var request = CreateRequest(HttpMethod.Get, $"{SpotifyConstants.PlaylistsUrl}?limit=50", accessToken);
        var response = await HttpClient.SendAsync(request, cancellationToken);
        CheckRateLimit(response);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Failed to get playlists: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Failed to get playlists: {response.StatusCode}");
        }

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        var playlists = new List<PlaylistSummary>();

        if (json.TryGetProperty("items", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                var playlist = new PlaylistSummary
                {
                    Id = item.GetProperty("id").GetString() ?? string.Empty,
                    Name = item.GetProperty("name").GetString() ?? string.Empty,
                    ImageUrl = ExtractImageUrl(item)
                };

                playlists.Add(playlist);
            }
        }

        Logger.LogInformation("Fetched {Count} playlists", playlists.Count);
        return new PlaylistListResponse { Playlists = playlists };
    }

    /// <inheritdoc />
    public async Task<string?> GetPlaylistImageAsync(string accessToken, string playlistId, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Getting image for playlist {PlaylistId}", playlistId);

        var url = $"{SpotifyConstants.PlaylistBaseUrl}/{playlistId}";
        var request = CreateRequest(HttpMethod.Get, url, accessToken);
        var response = await HttpClient.SendAsync(request, cancellationToken);
        CheckRateLimit(response);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Failed to get playlist image: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Failed to get playlist image: {response.StatusCode}");
        }

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        return ExtractImageUrl(json);
    }

    /// <inheritdoc />
    public async Task ChangePlaylistAsync(string accessToken, string playlistId, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Changing playback to playlist {PlaylistId}", playlistId);

        var contextUri = $"spotify:playlist:{playlistId}";
        var body = JsonSerializer.Serialize(new { context_uri = contextUri });

        var request = new HttpRequestMessage(HttpMethod.Put, SpotifyConstants.PlayUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await HttpClient.SendAsync(request, cancellationToken);
        CheckRateLimit(response);

        if (response.StatusCode == HttpStatusCode.NoContent || response.IsSuccessStatusCode)
        {
            Logger.LogInformation("Successfully changed playback to playlist {PlaylistId}", playlistId);
            return;
        }

        var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
        Logger.LogError("Failed to change playlist: {StatusCode} - {Body}", response.StatusCode, errorBody);
        throw new HttpRequestException($"Failed to change playlist: {response.StatusCode}");
    }

    /// <summary>
    /// Creates an HttpRequestMessage with bearer auth.
    /// </summary>
    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string accessToken)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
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
    /// Extracts the first image URL from a Spotify JSON object that has an "images" array.
    /// </summary>
    private static string? ExtractImageUrl(JsonElement json)
    {
        if (json.TryGetProperty("images", out var images) && images.GetArrayLength() > 0)
        {
            var firstImage = images[0];
            if (firstImage.TryGetProperty("url", out var url))
            {
                return url.GetString();
            }
        }

        return null;
    }
}
