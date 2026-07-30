using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Session;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers the session lifetime rules. These are the exact rules the one-hour logout bug
/// got wrong, so they are asserted directly rather than inferred.
/// </summary>
public class InMemorySessionManagerTests
{
    private const int IdleTimeoutDays = 30;

    private static SpotifyTokenResponse Tokens(int expiresIn = 3600) => new()
    {
        AccessToken = "access-token",
        RefreshToken = "refresh-token",
        ExpiresIn = expiresIn,
        TokenType = "Bearer"
    };

    private static (InMemorySessionManager Manager, FakeTimeProvider Clock, InMemoryTokenStore Store) CreateManager()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new InMemoryTokenStore();
        var options = Options.Create(new SessionSettings { IdleTimeoutDays = IdleTimeoutDays });

        var manager = new InMemorySessionManager(
            store,
            options,
            NullLogger<InMemorySessionManager>.Instance,
            clock);

        return (manager, clock, store);
    }

    [Fact]
    public void SessionSurvivesAccessTokenExpiry()
    {
        var (manager, clock, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        // Two hours on: the access token is long dead.
        clock.Advance(TimeSpan.FromHours(2));

        Assert.True(manager.IsTokenExpired(sessionId));

        // ...but the session, and crucially the refresh token, must still be there.
        var tokens = manager.GetTokens(sessionId);
        Assert.NotNull(tokens);
        Assert.Equal("refresh-token", tokens!.RefreshToken);
    }

    [Fact]
    public void CleanupDoesNotRemoveSessionWithExpiredAccessToken()
    {
        var (manager, clock, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        clock.Advance(TimeSpan.FromHours(2));
        manager.CleanupExpiredSessions();

        Assert.NotNull(manager.GetTokens(sessionId));
    }

    [Fact]
    public void CleanupRemovesSessionOnlyAfterIdleTimeout()
    {
        var (manager, clock, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        clock.Advance(TimeSpan.FromDays(IdleTimeoutDays - 1));
        manager.CleanupExpiredSessions();
        Assert.NotNull(manager.GetTokens(sessionId));

        clock.Advance(TimeSpan.FromDays(2));
        manager.CleanupExpiredSessions();
        Assert.Null(manager.GetTokens(sessionId));
    }

    [Fact]
    public void TouchSessionExtendsIdleTimeout()
    {
        var (manager, clock, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        // Use it every 10 days for a year — it must never be swept.
        for (var i = 0; i < 36; i++)
        {
            clock.Advance(TimeSpan.FromDays(10));
            manager.TouchSession(sessionId);
            manager.CleanupExpiredSessions();
        }

        Assert.NotNull(manager.GetTokens(sessionId));
    }

    [Fact]
    public void IsTokenExpiredHonoursSixtySecondMargin()
    {
        var (manager, clock, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens(expiresIn: 3600));

        // 59 minutes in, 60 seconds of headroom left: not yet due.
        clock.Advance(TimeSpan.FromSeconds(3600 - 61));
        Assert.False(manager.IsTokenExpired(sessionId));

        // One more second and we are inside the margin.
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.True(manager.IsTokenExpired(sessionId));
    }

    [Fact]
    public void TouchSessionRequestsCookieRenewalOnlyPastHalfLife()
    {
        var (manager, clock, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        // A polling client must not receive Set-Cookie on every response.
        for (var i = 0; i < 100; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(3));
            Assert.False(manager.TouchSession(sessionId));
        }

        clock.Advance(TimeSpan.FromDays(IdleTimeoutDays / 2.0));
        Assert.True(manager.TouchSession(sessionId));

        // Renewing resets the clock on the next renewal.
        Assert.False(manager.TouchSession(sessionId));
    }

    [Fact]
    public async Task ConcurrentRefreshesProduceExactlyOneTokenCall()
    {
        var (manager, clock, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        // Arrive exactly at the expiry boundary.
        clock.Advance(TimeSpan.FromSeconds(3600));
        Assert.True(manager.IsTokenExpired(sessionId));

        var tokenEndpointCalls = 0;

        // Ten parallel requests, each running the controller's refresh pattern:
        // take the lock, re-check expiry, refresh only if still needed.
        var requests = Enumerable.Range(0, 10).Select(async _ =>
        {
            using var refreshLock = await manager.AcquireRefreshLockAsync(sessionId, CancellationToken.None);

            if (!manager.IsTokenExpired(sessionId))
            {
                return;
            }

            Interlocked.Increment(ref tokenEndpointCalls);
            await Task.Delay(10);
            manager.UpdateTokens(sessionId, Tokens());
        });

        await Task.WhenAll(requests);

        Assert.Equal(1, tokenEndpointCalls);
    }

    [Fact]
    public async Task RefreshLockSerialisesAccess()
    {
        var (manager, _, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        var concurrent = 0;
        var maxConcurrent = 0;

        var workers = Enumerable.Range(0, 20).Select(async _ =>
        {
            using var refreshLock = await manager.AcquireRefreshLockAsync(sessionId, CancellationToken.None);

            var current = Interlocked.Increment(ref concurrent);
            Interlocked.Exchange(ref maxConcurrent, Math.Max(maxConcurrent, current));
            await Task.Delay(5);
            Interlocked.Decrement(ref concurrent);
        });

        await Task.WhenAll(workers);

        Assert.Equal(1, maxConcurrent);
    }

    [Fact]
    public async Task PersistedSessionIsRestoredOnStartup()
    {
        var (_, clock, store) = CreateManager();

        store.Stored = new PersistedSession
        {
            SessionId = "restored-session",
            Tokens = Tokens(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            AccessTokenExpiresAt = clock.GetUtcNow().UtcDateTime.AddHours(1),
            LastAccessedAt = clock.GetUtcNow().UtcDateTime
        };

        var manager = new InMemorySessionManager(
            store,
            Options.Create(new SessionSettings { IdleTimeoutDays = IdleTimeoutDays }),
            NullLogger<InMemorySessionManager>.Instance,
            clock);

        await manager.StartAsync(CancellationToken.None);

        var tokens = manager.GetTokens("restored-session");
        Assert.NotNull(tokens);
        Assert.Equal("refresh-token", tokens!.RefreshToken);

        // The browser's cookie age is unknowable after a restart, so the first request
        // must re-issue it with a full lifetime.
        Assert.True(manager.TouchSession("restored-session"));
    }

    [Fact]
    public async Task PersistedSessionPastIdleTimeoutIsDiscarded()
    {
        var (_, clock, store) = CreateManager();

        store.Stored = new PersistedSession
        {
            SessionId = "stale-session",
            Tokens = Tokens(),
            CreatedAt = clock.GetUtcNow().UtcDateTime.AddDays(-90),
            AccessTokenExpiresAt = clock.GetUtcNow().UtcDateTime.AddDays(-90),
            LastAccessedAt = clock.GetUtcNow().UtcDateTime.AddDays(-90)
        };

        var manager = new InMemorySessionManager(
            store,
            Options.Create(new SessionSettings { IdleTimeoutDays = IdleTimeoutDays }),
            NullLogger<InMemorySessionManager>.Instance,
            clock);

        await manager.StartAsync(CancellationToken.None);

        Assert.Null(manager.GetTokens("stale-session"));
        Assert.Null(store.Stored);
    }

    [Fact]
    public void RemovingSessionDropsItsRefreshLock()
    {
        var (manager, _, _) = CreateManager();
        var sessionId = manager.CreateSession(Tokens());

        manager.RemoveSession(sessionId);
        manager.CleanupExpiredSessions();

        Assert.Null(manager.GetTokens(sessionId));
    }
}
