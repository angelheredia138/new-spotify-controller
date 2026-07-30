using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpotifyController.Core.Exceptions;
using SpotifyController.Infrastructure.Models;

namespace SpotifyController.Infrastructure.Services;

/// <summary>
/// Shared translation of Spotify Web API responses into typed exceptions.
/// <para>
/// Defined once so that rate-limit handling and status-code preservation cannot drift
/// between services — the duplicated copies is how <c>Retry-After</c> came to be read
/// from the wrong property in two places at once.
/// </para>
/// </summary>
internal static class SpotifyResponseGuard
{
    /// <summary>Floor applied to a Retry-After value, so a zero never becomes a tight loop.</summary>
    private const int MinRetryAfterSeconds = 1;

    /// <summary>Ceiling applied to a Retry-After value, so a pathological header cannot wedge the client for a day.</summary>
    private const int MaxRetryAfterSeconds = 3600;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    /// <summary>
    /// Throws a typed exception if the response was not successful.
    /// </summary>
    /// <param name="response">The Spotify response.</param>
    /// <param name="operation">A short description of the attempted operation, used in logs and messages.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="SpotifyRateLimitException">Spotify returned 429.</exception>
    /// <exception cref="SpotifyApiException">Spotify returned any other non-success status.</exception>
    public static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        string operation,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retryAfter = ReadRetryAfterSeconds(response);
            logger.LogWarning(
                "{Operation} rate limited by Spotify — retry after {RetryAfter}s",
                operation,
                retryAfter);
            throw new SpotifyRateLimitException(retryAfter);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var error = ParseError(body);

        logger.LogError(
            "{Operation} failed: {StatusCode} - {Body}",
            operation,
            response.StatusCode,
            body);

        var message = string.IsNullOrWhiteSpace(error?.Message)
            ? $"{operation} failed: {(int)response.StatusCode} {response.StatusCode}"
            : $"{operation} failed: {error.Message}";

        throw new SpotifyApiException(response.StatusCode, message, error?.Reason);
    }

    /// <summary>
    /// Reads the Retry-After value from a 429 response, in whole seconds.
    /// <para>
    /// Uses <see cref="TimeSpan.TotalSeconds"/>, not <c>Seconds</c> — the latter is the
    /// seconds <em>component</em>, which silently turns <c>Retry-After: 90</c> into 30
    /// and <c>Retry-After: 3600</c> into 0.
    /// </para>
    /// </summary>
    /// <param name="response">The Spotify response.</param>
    /// <returns>The delay in seconds, clamped to a sane range.</returns>
    public static int ReadRetryAfterSeconds(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;

        TimeSpan? delay = retryAfter?.Delta;
        if (delay == null && retryAfter?.Date != null)
        {
            // Retry-After may also be an absolute HTTP date.
            delay = retryAfter.Date.Value - DateTimeOffset.UtcNow;
        }

        if (delay == null)
        {
            return MinRetryAfterSeconds;
        }

        var seconds = (int)Math.Ceiling(delay.Value.TotalSeconds);
        return Math.Clamp(seconds, MinRetryAfterSeconds, MaxRetryAfterSeconds);
    }

    /// <summary>
    /// Parses Spotify's error envelope, returning null if the body is empty or not JSON.
    /// </summary>
    private static SpotifyErrorDto? ParseError(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SpotifyErrorEnvelopeDto>(body, JsonOptions)?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
