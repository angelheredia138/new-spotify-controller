using System.Text.Json;
using DiscordAgent.Configuration;
using DiscordAgent.Rpc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DiscordAgent.Auth;

/// <summary>
/// The result of authenticating a Discord connection.
/// </summary>
public enum AuthOutcome
{
    /// <summary>The connection is authenticated.</summary>
    Authenticated,

    /// <summary>There is no usable grant. Someone must run <c>--authorize</c> on the PC.</summary>
    NeedsAuthorization,

    /// <summary>
    /// Discord refused the RPC scopes. This is what withdrawal of the undocumented
    /// app-owner exception would look like (research §9, risk 1).
    /// </summary>
    ScopeRevoked
}

/// <summary>
/// The result of <see cref="DiscordAuthenticator.AuthenticateAsync"/>.
/// </summary>
/// <param name="Outcome">What happened.</param>
/// <param name="User">The authenticated user object, when <paramref name="Outcome"/> is <see cref="AuthOutcome.Authenticated"/>.</param>
public sealed record AuthResult(AuthOutcome Outcome, JsonElement User);

/// <summary>
/// Authorizes, authenticates and refreshes this agent's Discord grant.
/// <para>
/// The rule carried over from the Pi's session handling (audit P0-18): only a rejected
/// grant may end authorization. A network failure while refreshing is transient and
/// leaves the stored grant alone.
/// </para>
/// </summary>
public class DiscordAuthenticator
{
    /// <summary>
    /// The scopes requested. All are restricted; the app-owner exception grants them.
    /// <c>messages.read</c> lets the agent see messages in the calls it watches even while
    /// the Discord window is focused, when Discord sends no notifications. A grant from
    /// before it was added still works; only that falls back to notifications.
    /// </summary>
    public static readonly IReadOnlyList<string> Scopes = new[]
    {
        "rpc",
        "rpc.voice.read",
        "rpc.voice.write",
        "rpc.notifications.read",
        "messages.read"
    };

    /// <summary>
    /// <c>AUTHORIZE</c> waits for a person to click the consent dialog.
    /// </summary>
    private static readonly TimeSpan ConsentTimeout = TimeSpan.FromMinutes(5);

    private readonly TokenStore Store;
    private readonly DiscordOAuthClient OAuth;
    private readonly DiscordAppOptions Options;
    private readonly TimeProvider Clock;
    private readonly ILogger<DiscordAuthenticator> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordAuthenticator"/> class.
    /// </summary>
    /// <param name="store">The token store.</param>
    /// <param name="oauth">The token endpoint client.</param>
    /// <param name="options">The Discord application options.</param>
    /// <param name="clock">The time provider.</param>
    /// <param name="logger">The logger instance.</param>
    public DiscordAuthenticator(
        TokenStore store,
        DiscordOAuthClient oauth,
        IOptions<DiscordAppOptions> options,
        TimeProvider clock,
        ILogger<DiscordAuthenticator> logger)
    {
        Store = store;
        OAuth = oauth;
        Options = options.Value;
        Clock = clock;
        Logger = logger;
    }

    /// <summary>
    /// Authenticates a connection with the stored grant, refreshing it first if it is
    /// near expiry or if Discord rejects it.
    /// </summary>
    /// <param name="client">A connected client.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="HttpRequestException">The grant needed refreshing and Discord was unreachable. Transient.</exception>
    public async Task<AuthResult> AuthenticateAsync(DiscordRpcClient client, CancellationToken cancellationToken)
    {
        var token = await Store.LoadAsync(cancellationToken);
        if (token == null)
        {
            Logger.LogWarning("No stored Discord grant — run DiscordAgent --authorize on the PC");
            return new AuthResult(AuthOutcome.NeedsAuthorization, default);
        }

        var refreshed = false;
        if (IsNearExpiry(token))
        {
            var refresh = await TryRefreshAsync(token, cancellationToken);
            if (refresh.Terminal != null)
            {
                return new AuthResult(refresh.Terminal.Value, default);
            }

            if (refresh.Token != null)
            {
                token = refresh.Token;
                refreshed = true;
            }
            else if (token.ExpiresAt <= Clock.GetUtcNow())
            {
                throw new HttpRequestException("The Discord grant has expired and could not be refreshed yet.");
            }
        }

        try
        {
            return await SendAuthenticateAsync(client, token, cancellationToken);
        }
        catch (DiscordRpcException ex) when (!refreshed)
        {
            Logger.LogInformation("Discord rejected the stored access token ({Code}); refreshing once", ex.Code);

            var refresh = await TryRefreshAsync(token, cancellationToken);
            if (refresh.Terminal != null)
            {
                return new AuthResult(refresh.Terminal.Value, default);
            }

            if (refresh.Token == null)
            {
                throw new HttpRequestException("The Discord grant was rejected and could not be refreshed yet.", ex);
            }

            try
            {
                return await SendAuthenticateAsync(client, refresh.Token, cancellationToken);
            }
            catch (DiscordRpcException retryEx)
            {
                Logger.LogWarning("Discord rejected a freshly refreshed token ({Code}) — re-authorization required", retryEx.Code);
                return new AuthResult(AuthOutcome.NeedsAuthorization, default);
            }
        }
        catch (DiscordRpcException ex)
        {
            Logger.LogWarning("Discord rejected a freshly refreshed token ({Code}) — re-authorization required", ex.Code);
            return new AuthResult(AuthOutcome.NeedsAuthorization, default);
        }
    }

    /// <summary>
    /// Refreshes the stored grant if it is near expiry. Called periodically while a
    /// connection is up, so a long-lived connection never lets the grant lapse.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A terminal outcome if the grant is dead, otherwise null.</returns>
    public async Task<AuthOutcome?> EnsureFreshAsync(CancellationToken cancellationToken)
    {
        var token = await Store.LoadAsync(cancellationToken);
        if (token == null)
        {
            return AuthOutcome.NeedsAuthorization;
        }

        if (!IsNearExpiry(token))
        {
            return null;
        }

        var refresh = await TryRefreshAsync(token, cancellationToken);
        return refresh.Terminal;
    }

    /// <summary>
    /// Runs the interactive consent flow: <c>AUTHORIZE</c> (shows a dialog in Discord),
    /// exchange the code, store the grant, then <c>AUTHENTICATE</c> to prove it works.
    /// </summary>
    /// <param name="client">A connected client.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The <c>AUTHENTICATE</c> response, describing the user, scopes and expiry.</returns>
    public async Task<JsonElement> AuthorizeInteractiveAsync(DiscordRpcClient client, CancellationToken cancellationToken)
    {
        var authorization = await client.SendCommandAsync(
            RpcCommands.Authorize,
            new { ClientId = Options.ClientId, Scopes },
            cancellationToken,
            timeout: ConsentTimeout);

        var code = authorization.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("AUTHORIZE returned no code.");

        var token = await OAuth.ExchangeCodeAsync(code, cancellationToken);
        await Store.SaveAsync(token, cancellationToken);
        Logger.LogInformation("Stored Discord grant; scopes {Scopes}, expires {ExpiresAt:u}", token.Scope, token.ExpiresAt);

        return await client.SendCommandAsync(
            RpcCommands.Authenticate,
            new { token.AccessToken },
            cancellationToken);
    }

    private bool IsNearExpiry(StoredToken token)
    {
        return token.ExpiresAt - Clock.GetUtcNow() <= Options.RefreshMargin;
    }

    private static async Task<AuthResult> SendAuthenticateAsync(
        DiscordRpcClient client,
        StoredToken token,
        CancellationToken cancellationToken)
    {
        var data = await client.SendCommandAsync(
            RpcCommands.Authenticate,
            new { token.AccessToken },
            cancellationToken);

        var user = data.TryGetProperty("user", out var userElement) ? userElement.Clone() : default;
        return new AuthResult(AuthOutcome.Authenticated, user);
    }

    /// <summary>
    /// Refreshes the grant and stores the result.
    /// </summary>
    /// <returns>
    /// The new grant; or a terminal outcome if the grant is dead; or neither if the
    /// failure was transient and the old grant should be kept.
    /// </returns>
    private async Task<(StoredToken? Token, AuthOutcome? Terminal)> TryRefreshAsync(
        StoredToken token,
        CancellationToken cancellationToken)
    {
        try
        {
            Logger.LogInformation("Refreshing Discord grant (expires {ExpiresAt:u})", token.ExpiresAt);
            var refreshed = await OAuth.RefreshAsync(token.RefreshToken, cancellationToken);
            await Store.SaveAsync(refreshed, cancellationToken);
            Logger.LogInformation("Discord grant refreshed; now expires {ExpiresAt:u}", refreshed.ExpiresAt);
            return (refreshed, null);
        }
        catch (DiscordOAuthException ex) when (ex.IsScopeRejected)
        {
            Logger.LogError("Discord refused the RPC scopes on refresh — the app-owner exception may have been withdrawn");
            return (null, AuthOutcome.ScopeRevoked);
        }
        catch (DiscordOAuthException ex) when (ex.IsGrantRejected)
        {
            Logger.LogWarning("Discord rejected the refresh token — re-authorization required");
            Store.Clear();
            return (null, AuthOutcome.NeedsAuthorization);
        }
        catch (DiscordOAuthException ex) when (!ex.IsTransient)
        {
            Logger.LogWarning("Discord refused the refresh ({Message}) — re-authorization required", ex.Message);
            return (null, AuthOutcome.NeedsAuthorization);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is DiscordOAuthException or HttpRequestException or TaskCanceledException)
        {
            Logger.LogWarning("Discord grant refresh failed transiently ({Message}); keeping the current grant", ex.Message);
            return (null, null);
        }
    }
}
