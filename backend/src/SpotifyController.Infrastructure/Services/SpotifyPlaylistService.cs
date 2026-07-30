using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpotifyController.Core.Constants;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Models;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Implements Spotify playlist operations using a typed HttpClient.
/// </summary>
public class SpotifyPlaylistService : ISpotifyPlaylistService
{
    /// <summary>
    /// Maximum playlists Spotify will return in one page.
    /// </summary>
    private const int PlaylistPageSize = 50;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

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

        var url = $"{SpotifyConstants.PlaylistsUrl}?limit={PlaylistPageSize}";
        var request = CreateRequest(HttpMethod.Get, url, accessToken);
        var response = await HttpClient.SendAsync(request, cancellationToken);
        await SpotifyResponseGuard.EnsureSuccessAsync(response, "Get playlists", Logger, cancellationToken);

        var page = await response.Content.ReadFromJsonAsync<SpotifyPlaylistPageDto>(JsonOptions, cancellationToken);

        // Spotify can include null entries for playlists the user has lost access to.
        var playlists = (page?.Items ?? [])
            .Where(item => item != null && !string.IsNullOrEmpty(item.Id))
            .Select(item => new PlaylistSummary
            {
                Id = item!.Id!,
                Name = item.Name ?? string.Empty,
                ImageUrl = FirstImageUrl(item.Images)
            })
            .ToList();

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
        await SpotifyResponseGuard.EnsureSuccessAsync(response, "Get playlist image", Logger, cancellationToken);

        var playlist = await response.Content.ReadFromJsonAsync<SpotifyPlaylistDto>(JsonOptions, cancellationToken);
        return FirstImageUrl(playlist?.Images);
    }

    /// <inheritdoc />
    public async Task ChangePlaylistAsync(string accessToken, string playlistId, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Changing playback to playlist {PlaylistId}", playlistId);

        var contextUri = $"spotify:playlist:{playlistId}";
        var body = JsonSerializer.Serialize(new { context_uri = contextUri });

        var request = CreateRequest(HttpMethod.Put, SpotifyConstants.PlayUrl, accessToken);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await HttpClient.SendAsync(request, cancellationToken);
        await SpotifyResponseGuard.EnsureSuccessAsync(response, "Change playlist", Logger, cancellationToken);

        Logger.LogInformation("Successfully changed playback to playlist {PlaylistId}", playlistId);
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
    /// Returns the first usable URL from a Spotify image list.
    /// </summary>
    private static string? FirstImageUrl(IReadOnlyList<SpotifyImageDto>? images)
    {
        return images?.FirstOrDefault(image => !string.IsNullOrEmpty(image?.Url))?.Url;
    }
}
