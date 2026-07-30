using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Constants;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Models;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Implements Spotify OAuth authentication operations including code exchange,
/// token refresh, and user profile retrieval.
/// </summary>
public class SpotifyAuthService : ISpotifyAuthService
{
    /// <summary>
    /// Bytes of entropy in the generated OAuth state parameter.
    /// </summary>
    private const int StateEntropyBytes = 32;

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
    public LoginChallenge CreateLoginChallenge()
    {
        var state = Convert.ToBase64String(RandomNumberGenerator.GetBytes(StateEntropyBytes))
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');

        var queryParams = HttpUtility.ParseQueryString(string.Empty);
        queryParams["client_id"] = Options.ClientId;
        queryParams["response_type"] = "code";
        queryParams["redirect_uri"] = Options.RedirectUri;
        queryParams["scope"] = Options.Scopes;
        queryParams["state"] = state;

        var url = $"{SpotifyConstants.AuthorizeUrl}?{queryParams}";

        Logger.LogInformation("Generated Spotify login URL");
        return new LoginChallenge { Url = url, State = state };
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

        var tokens = await SendTokenRequestAsync(requestBody, "Token exchange", cancellationToken);

        Logger.LogInformation("Successfully exchanged code for tokens");

        return new SpotifyTokenResponse
        {
            AccessToken = tokens.AccessToken,
            RefreshToken = tokens.RefreshToken ?? string.Empty,
            ExpiresIn = tokens.ExpiresIn,
            TokenType = tokens.TokenType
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

        var tokens = await SendTokenRequestAsync(requestBody, "Token refresh", cancellationToken);

        Logger.LogInformation("Successfully refreshed access token");

        return new SpotifyTokenResponse
        {
            AccessToken = tokens.AccessToken,
            // Spotify only returns a new refresh token when it rotates one.
            RefreshToken = tokens.RefreshToken ?? refreshToken,
            ExpiresIn = tokens.ExpiresIn,
            TokenType = tokens.TokenType
        };
    }

    /// <inheritdoc />
    public async Task<SpotifyUserProfile> GetCurrentUserAsync(string accessToken, CancellationToken cancellationToken)
    {
        Logger.LogInformation("Fetching current user profile from Spotify");

        var request = new HttpRequestMessage(HttpMethod.Get, SpotifyConstants.CurrentUserUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await HttpClient.SendAsync(request, cancellationToken);
        await SpotifyResponseGuard.EnsureSuccessAsync(response, "Fetch user profile", Logger, cancellationToken);

        var user = await response.Content.ReadFromJsonAsync<SpotifyUserDto>(JsonOptions, cancellationToken);

        var profile = new SpotifyUserProfile
        {
            DisplayName = user?.DisplayName ?? string.Empty,
            Email = user?.Email ?? string.Empty,
            SpotifyId = user?.Id ?? string.Empty,
            ImageUrl = user?.Images?.FirstOrDefault(image => !string.IsNullOrEmpty(image?.Url))?.Url
        };

        Logger.LogInformation("Successfully fetched profile for user: {DisplayName}", profile.DisplayName);
        return profile;
    }

    /// <summary>
    /// Posts to Spotify's token endpoint and translates failures into a typed exception
    /// carrying the status and OAuth error code.
    /// </summary>
    /// <param name="requestBody">The form-encoded grant request.</param>
    /// <param name="operation">A short description used in logs and messages.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The deserialized token payload.</returns>
    /// <exception cref="SpotifyAuthException">Spotify returned a non-success status.</exception>
    private async Task<SpotifyTokenDto> SendTokenRequestAsync(
        FormUrlEncodedContent requestBody,
        string operation,
        CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, SpotifyConstants.TokenUrl)
        {
            Content = requestBody
        };

        AddClientAuthHeader(request);

        var response = await HttpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var errorCode = ParseTokenErrorCode(errorBody);

            Logger.LogError(
                "{Operation} failed: {StatusCode} - {Body}",
                operation,
                response.StatusCode,
                errorBody);

            throw new SpotifyAuthException(
                response.StatusCode,
                $"{operation} failed: {(int)response.StatusCode} {response.StatusCode}",
                errorCode);
        }

        return await response.Content.ReadFromJsonAsync<SpotifyTokenDto>(JsonOptions, cancellationToken)
            ?? throw new SpotifyAuthException(
                response.StatusCode,
                $"{operation} returned a token response that could not be read");
    }

    /// <summary>
    /// Reads the OAuth <c>error</c> code from a token endpoint failure body.
    /// This is what distinguishes a permanently dead grant from a transient failure.
    /// </summary>
    private static string? ParseTokenErrorCode(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SpotifyTokenErrorDto>(body, JsonOptions)?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Adds the Basic authentication header to the request.
    /// </summary>
    private void AddClientAuthHeader(HttpRequestMessage request)
    {
        var credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{Options.ClientId}:{Options.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
    }
}
