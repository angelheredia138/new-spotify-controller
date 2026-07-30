using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using SpotifyController.Core.Constants;
using SpotifyController.Core.Exceptions;
using SpotifyController.Infrastructure.Services;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers the translation of Spotify responses into typed exceptions, including the
/// Retry-After parsing that silently returned the wrong number for years.
/// </summary>
public class SpotifyResponseGuardTests
{
    private static HttpResponseMessage RateLimited(TimeSpan? delta = null, DateTimeOffset? date = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        if (delta != null)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(delta.Value);
        }
        else if (date != null)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(date.Value);
        }

        return response;
    }

    [Theory]
    [InlineData(90, 90)]     // The bug: TimeSpan.Seconds gave 30 here.
    [InlineData(3600, 3600)] // The bug: TimeSpan.Seconds gave 0 here.
    [InlineData(1, 1)]
    [InlineData(59, 59)]
    [InlineData(61, 61)]
    public void ReadRetryAfterUsesTotalSeconds(int header, int expected)
    {
        using var response = RateLimited(TimeSpan.FromSeconds(header));

        Assert.Equal(expected, SpotifyResponseGuard.ReadRetryAfterSeconds(response));
    }

    [Fact]
    public void ReadRetryAfterFallsBackWhenHeaderAbsent()
    {
        using var response = RateLimited();

        Assert.Equal(1, SpotifyResponseGuard.ReadRetryAfterSeconds(response));
    }

    [Fact]
    public void ReadRetryAfterIsClampedToACeiling()
    {
        using var response = RateLimited(TimeSpan.FromDays(2));

        Assert.Equal(3600, SpotifyResponseGuard.ReadRetryAfterSeconds(response));
    }

    [Fact]
    public async Task RateLimitThrowsTypedExceptionCarryingTheDelay()
    {
        using var response = RateLimited(TimeSpan.FromSeconds(90));

        var ex = await Assert.ThrowsAsync<SpotifyRateLimitException>(() =>
            SpotifyResponseGuard.EnsureSuccessAsync(response, "Play", NullLogger.Instance, CancellationToken.None));

        Assert.Equal(90, ex.RetryAfterSeconds);
        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
    }

    [Fact]
    public async Task NoActiveDeviceIsSurfacedAsItsOwnCondition()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(
                """{"error":{"status":404,"message":"Player command failed: No active device found","reason":"NO_ACTIVE_DEVICE"}}""",
                Encoding.UTF8,
                "application/json")
        };

        var ex = await Assert.ThrowsAsync<SpotifyApiException>(() =>
            SpotifyResponseGuard.EnsureSuccessAsync(response, "Play", NullLogger.Instance, CancellationToken.None));

        Assert.True(ex.IsNoActiveDevice);
        Assert.False(ex.IsUnauthorized);
        Assert.False(ex.IsTransient);
        Assert.Equal(SpotifyConstants.NoActiveDeviceReason, ex.Reason);
    }

    [Fact]
    public async Task UnauthorizedIsDistinguishedFromEverythingElse()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent(
                """{"error":{"status":401,"message":"The access token expired"}}""",
                Encoding.UTF8,
                "application/json")
        };

        var ex = await Assert.ThrowsAsync<SpotifyApiException>(() =>
            SpotifyResponseGuard.EnsureSuccessAsync(response, "Play", NullLogger.Instance, CancellationToken.None));

        Assert.True(ex.IsUnauthorized);
        Assert.False(ex.IsNoActiveDevice);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ServerErrorsAreMarkedTransient(HttpStatusCode status)
    {
        using var response = new HttpResponseMessage(status);

        var ex = await Assert.ThrowsAsync<SpotifyApiException>(() =>
            SpotifyResponseGuard.EnsureSuccessAsync(response, "Play", NullLogger.Instance, CancellationToken.None));

        Assert.True(ex.IsTransient);
        Assert.False(ex.IsUnauthorized);
    }

    [Fact]
    public async Task NonJsonErrorBodyDoesNotThrowWhileParsing()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("<html>gateway error</html>", Encoding.UTF8, "text/html")
        };

        var ex = await Assert.ThrowsAsync<SpotifyApiException>(() =>
            SpotifyResponseGuard.EnsureSuccessAsync(response, "Play", NullLogger.Instance, CancellationToken.None));

        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
        Assert.Null(ex.Reason);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.NoContent)]
    public async Task SuccessfulResponsesPassThrough(HttpStatusCode status)
    {
        using var response = new HttpResponseMessage(status);

        await SpotifyResponseGuard.EnsureSuccessAsync(response, "Play", NullLogger.Instance, CancellationToken.None);
    }
}
