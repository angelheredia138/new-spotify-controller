using System.Net;

namespace SpotifyController.Core.Exceptions;

/// <summary>
/// Exception thrown when Spotify returns a 429 (Too Many Requests) rate limit response.
/// Carries the Retry-After value so controllers can propagate it to the caller.
/// </summary>
public class SpotifyRateLimitException : SpotifyApiException
{
    /// <summary>
    /// The number of seconds the caller should wait before retrying, as returned by Spotify.
    /// </summary>
    public int RetryAfterSeconds { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="SpotifyRateLimitException"/> class.
    /// </summary>
    /// <param name="retryAfterSeconds">The Retry-After value in seconds from the Spotify response.</param>
    public SpotifyRateLimitException(int retryAfterSeconds)
        : base(
            HttpStatusCode.TooManyRequests,
            $"Spotify rate limit exceeded. Retry after {retryAfterSeconds} seconds.")
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}
