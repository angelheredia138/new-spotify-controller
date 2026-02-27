using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Web;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Implements Spotify OAuth authentication operations including code exchange,
/// token refresh, and user profile retrieval.
/// </summary>
public class SpotifyAuthService : ISpotifyAuthService
{
    private readonly HttpClient HttpClient;
    private readonly SpotifyOptions Options;
    private readonly ILogger<SpotifyAuthService> Logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="SpotifyAuthService"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client injected via typed client registration.</param>
    /// <param name="options">The Spotify configuration options.</param>
    /// <param name="logger">The logger instance.</param>
    public SpotifyAuthService(
        HttpClient httpClient,
        IOptions<SpotifyOptions> options,
        ILogger<SpotifyAuthService> logger)
    {
        HttpClient = httpClient;
        Options = options.Value;
        Logger = logger;
    }

    /// <inheritdoc />
    public LoginUrlResponse GetLoginUrl()
    {
        var queryParams = HttpUtility.ParseQueryString(string.Empty);
        queryParams["client_id"] = Options.ClientId;
        queryParams["response_type"] = "code";
        queryParams["redirect_uri"] = Options.RedirectUri;
        queryParams["scope"] = Options.Scopes;

        var url = $"https://accounts.spotify.com/authorize?{queryParams}";

        Logger.LogInformation("Generated Spotify login URL");
        return new LoginUrlResponse { Url = url };
    }

    /// <inheritdoc />
    public async Task<SpotifyTokenResponse> ExchangeCodeAsync(string code, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Exchanging authorization code for tokens");

        var requestBody = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = Options.RedirectUri
        });

        var request = new HttpRequestMessage(HttpMethod.Post, "https://accounts.spotify.com/api/token")
        {
            Content = requestBody
        };

        AddClientAuthHeader(request);

        var response = await HttpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Token exchange failed: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Spotify token exchange failed: {response.StatusCode}");
        }

        var tokenResponse = await response.Content.ReadFromJsonAsync<SpotifyTokenDto>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Failed to deserialize Spotify token response");

        Logger.LogInformation("Successfully exchanged code for tokens");

        return new SpotifyTokenResponse
        {
            AccessToken = tokenResponse.AccessToken,
            RefreshToken = tokenResponse.RefreshToken ?? string.Empty,
            ExpiresIn = tokenResponse.ExpiresIn,
            TokenType = tokenResponse.TokenType
        };
    }

    /// <inheritdoc />
    public async Task<SpotifyTokenResponse> RefreshTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Refreshing access token");

        var requestBody = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken
        });

        var request = new HttpRequestMessage(HttpMethod.Post, "https://accounts.spotify.com/api/token")
        {
            Content = requestBody
        };

        AddClientAuthHeader(request);

        var response = await HttpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Token refresh failed: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Spotify token refresh failed: {response.StatusCode}");
        }

        var tokenResponse = await response.Content.ReadFromJsonAsync<SpotifyTokenDto>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Failed to deserialize Spotify token response");

        Logger.LogInformation("Successfully refreshed access token");

        return new SpotifyTokenResponse
        {
            AccessToken = tokenResponse.AccessToken,
            // Spotify may not return a new refresh token on refresh; keep the old one.
            RefreshToken = tokenResponse.RefreshToken ?? refreshToken,
            ExpiresIn = tokenResponse.ExpiresIn,
            TokenType = tokenResponse.TokenType
        };
    }

    /// <inheritdoc />
    public async Task<SpotifyUserProfile> GetCurrentUserAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Fetching current user profile from Spotify");

        var request = new HttpRequestMessage(HttpMethod.Get, "https://api.spotify.com/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await HttpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            Logger.LogError("Failed to fetch user profile: {StatusCode} - {Body}", response.StatusCode, errorBody);
            throw new HttpRequestException($"Spotify profile fetch failed: {response.StatusCode}");
        }

        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);

        var profile = new SpotifyUserProfile
        {
            DisplayName = json.GetProperty("display_name").GetString() ?? string.Empty,
            Email = json.TryGetProperty("email", out var email) ? email.GetString() ?? string.Empty : string.Empty,
            SpotifyId = json.GetProperty("id").GetString() ?? string.Empty,
            ImageUrl = ExtractImageUrl(json)
        };

        Logger.LogInformation("Successfully fetched profile for user: {DisplayName}", profile.DisplayName);
        return profile;
    }

    /// <summary>
    /// Adds the Basic authentication header (client_id:client_secret) to the request.
    /// </summary>
    private void AddClientAuthHeader(HttpRequestMessage request)
    {
        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{Options.ClientId}:{Options.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
    }

    /// <summary>
    /// Extracts the first image URL from the Spotify user profile response.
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

    /// <summary>
    /// Internal DTO for deserializing Spotify's snake_case token response.
    /// </summary>
    private class SpotifyTokenDto
    {
        public string AccessToken { get; set; } = string.Empty;
        public string? RefreshToken { get; set; }
        public int ExpiresIn { get; set; }
        public string TokenType { get; set; } = string.Empty;
    }
}
