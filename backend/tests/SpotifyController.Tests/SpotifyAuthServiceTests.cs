using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Infrastructure.Services;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers the distinction the session's survival depends on: a grant Spotify has
/// permanently rejected versus a failure that will pass.
/// </summary>
public class SpotifyAuthServiceTests
{
    private static SpotifyAuthService CreateService(StubHttpMessageHandler handler)
    {
        return new SpotifyAuthService(
            handler.CreateClient(),
            Options.Create(new SpotifyOptions
            {
                ClientId = "client-id",
                ClientSecret = "client-secret",
                RedirectUri = "http://127.0.0.1:5000/callback"
            }),
            NullLogger<SpotifyAuthService>.Instance);
    }

    [Fact]
    public async Task RejectedGrantIsReportedAsSuch()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            """{"error":"invalid_grant","error_description":"Refresh token revoked"}""",
            HttpStatusCode.BadRequest);

        var service = CreateService(handler);

        var ex = await Assert.ThrowsAsync<SpotifyAuthException>(() =>
            service.RefreshTokenAsync("dead-refresh-token", CancellationToken.None));

        Assert.True(ex.IsGrantRejected);
        Assert.Equal("invalid_grant", ex.ErrorCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task ServerErrorsAreNotTreatedAsRejectedGrants(HttpStatusCode status)
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueStatus(status);

        var service = CreateService(handler);

        var ex = await Assert.ThrowsAsync<SpotifyAuthException>(() =>
            service.RefreshTokenAsync("healthy-refresh-token", CancellationToken.None));

        // This is the assertion that keeps a Spotify outage from logging the user out.
        Assert.False(ex.IsGrantRejected);
    }

    [Fact]
    public async Task BadRequestWithoutInvalidGrantIsNotARejectedGrant()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""{"error":"invalid_request"}""", HttpStatusCode.BadRequest);

        var service = CreateService(handler);

        var ex = await Assert.ThrowsAsync<SpotifyAuthException>(() =>
            service.RefreshTokenAsync("refresh-token", CancellationToken.None));

        Assert.False(ex.IsGrantRejected);
    }

    [Fact]
    public async Task NetworkFailureIsNotAnAuthFailure()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueNetworkFailure();

        var service = CreateService(handler);

        // A dropped connection surfaces as a transport error, never as a rejected grant.
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            service.RefreshTokenAsync("refresh-token", CancellationToken.None));
    }

    [Fact]
    public async Task CancellationIsNotAnAuthFailure()
    {
        using var handler = new StubHttpMessageHandler();
        handler.Enqueue(_ => throw new TaskCanceledException("Simulated timeout"));

        var service = CreateService(handler);

        await Assert.ThrowsAsync<TaskCanceledException>(() =>
            service.RefreshTokenAsync("refresh-token", CancellationToken.None));
    }

    [Fact]
    public async Task RefreshKeepsExistingRefreshTokenWhenSpotifyDoesNotRotateIt()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            """{"access_token":"new-access","token_type":"Bearer","expires_in":3600}""");

        var service = CreateService(handler);

        var tokens = await service.RefreshTokenAsync("original-refresh", CancellationToken.None);

        Assert.Equal("new-access", tokens.AccessToken);
        Assert.Equal("original-refresh", tokens.RefreshToken);
        Assert.Equal(3600, tokens.ExpiresIn);
    }

    [Fact]
    public async Task RefreshAdoptsARotatedRefreshToken()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson(
            """{"access_token":"new-access","refresh_token":"rotated-refresh","token_type":"Bearer","expires_in":3600}""");

        var service = CreateService(handler);

        var tokens = await service.RefreshTokenAsync("original-refresh", CancellationToken.None);

        Assert.Equal("rotated-refresh", tokens.RefreshToken);
    }

    [Fact]
    public void LoginChallengeKeepsStateOutOfTheResponseBody()
    {
        using var handler = new StubHttpMessageHandler();
        var service = CreateService(handler);

        var challenge = service.CreateLoginChallenge();

        Assert.NotEmpty(challenge.State);
        Assert.Contains($"state={challenge.State}", challenge.Url);
        Assert.Contains("client_id=client-id", challenge.Url);
    }

    [Fact]
    public async Task ProfileWithoutOptionalFieldsDoesNotThrow()
    {
        using var handler = new StubHttpMessageHandler();
        handler.EnqueueJson("""{"id":"user-1"}""");

        var service = CreateService(handler);

        var profile = await service.GetCurrentUserAsync("access-token", CancellationToken.None);

        Assert.Equal("user-1", profile.SpotifyId);
        Assert.Equal(string.Empty, profile.DisplayName);
        Assert.Null(profile.ImageUrl);
    }
}
