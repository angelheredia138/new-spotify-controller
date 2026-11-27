using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using DiscordAgent.Configuration;
using Microsoft.Extensions.Options;

namespace DiscordAgent.Auth;

/// <summary>
/// Thrown when Discord's token endpoint rejects an exchange or refresh.
/// </summary>
public class DiscordOAuthException : Exception
{
    /// <summary>
    /// The HTTP status Discord returned.
    /// </summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>
    /// The OAuth2 <c>error</c> value, such as <c>invalid_grant</c>, or null.
    /// </summary>
    public string? Error { get; }

    /// <summary>
    /// Whether the grant itself was rejected — the refresh token is dead and only
    /// re-authorizing will help.
    /// </summary>
    public bool IsGrantRejected => Error == "invalid_grant";

    /// <summary>
    /// Whether Discord refused the scopes. This is what withdrawal of the app-owner
    /// exception would look like.
    /// </summary>
    public bool IsScopeRejected => Error == "invalid_scope";

    /// <summary>
    /// Whether the failure is on Discord's side and worth retrying later.
    /// </summary>
    public bool IsTransient => (int)StatusCode >= 500 || StatusCode == HttpStatusCode.TooManyRequests;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordOAuthException"/> class.
    /// </summary>
    /// <param name="statusCode">The HTTP status.</param>
    /// <param name="error">The OAuth2 error value.</param>
    /// <param name="message">A description.</param>
    public DiscordOAuthException(HttpStatusCode statusCode, string? error, string message)
        : base(message)
    {
        StatusCode = statusCode;
        Error = error;
    }
}

/// <summary>
/// Typed client for Discord's OAuth2 token endpoint.
/// </summary>
public class DiscordOAuthClient
{
    private const string TokenEndpoint = "https://discord.com/api/v10/oauth2/token";

    private readonly HttpClient Http;
    private readonly DiscordAppOptions Options;
    private readonly TimeProvider Clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordOAuthClient"/> class.
    /// </summary>
    /// <param name="http">The typed HttpClient.</param>
    /// <param name="options">The Discord application options.</param>
    /// <param name="clock">The time provider.</param>
    public DiscordOAuthClient(HttpClient http, IOptions<DiscordAppOptions> options, TimeProvider clock)
    {
        Http = http;
        Options = options.Value;
        Clock = clock;
    }

    /// <summary>
    /// Exchanges an <c>AUTHORIZE</c> code for a grant.
    /// </summary>
    /// <param name="code">The code from <c>AUTHORIZE</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new grant.</returns>
    public virtual Task<StoredToken> ExchangeCodeAsync(string code, CancellationToken cancellationToken)
    {
        return RequestAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = Options.RedirectUri
            },
            cancellationToken);
    }

    /// <summary>
    /// Refreshes a grant.
    /// </summary>
    /// <param name="refreshToken">The current refresh token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The refreshed grant.</returns>
    public virtual Task<StoredToken> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        return RequestAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken
            },
            cancellationToken);
    }

    private async Task<StoredToken> RequestAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        form["client_id"] = Options.ClientId;
        form["client_secret"] = Options.ClientSecret;

        using var response = await Http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string? error = null;
            string? description = null;
            try
            {
                var failure = JsonSerializer.Deserialize<TokenErrorDto>(body);
                error = failure?.Error;
                description = failure?.ErrorDescription;
            }
            catch (JsonException)
            {
                // Not JSON — keep the status alone.
            }

            // The body never contains the secret, but log only the parsed fields anyway.
            throw new DiscordOAuthException(
                response.StatusCode,
                error,
                $"Discord token endpoint returned {(int)response.StatusCode} {error}: {description}");
        }

        var dto = JsonSerializer.Deserialize<TokenDto>(body)
            ?? throw new DiscordOAuthException(response.StatusCode, null, "Discord token endpoint returned an empty body.");

        return new StoredToken(
            dto.AccessToken,
            dto.RefreshToken,
            Clock.GetUtcNow().AddSeconds(dto.ExpiresIn),
            dto.Scope);
    }

    private sealed class TokenDto
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; } = string.Empty;

        [JsonPropertyName("refresh_token")]
        public string RefreshToken { get; set; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonPropertyName("scope")]
        public string Scope { get; set; } = string.Empty;
    }

    private sealed class TokenErrorDto
    {
        [JsonPropertyName("error")]
        public string? Error { get; set; }

        [JsonPropertyName("error_description")]
        public string? ErrorDescription { get; set; }
    }
}
