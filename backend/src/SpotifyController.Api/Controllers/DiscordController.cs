using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using SpotifyController.Api.Infrastructure;
using SpotifyController.Api.Models;
using SpotifyController.Api.Session;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
using SpotifyController.Core.Interfaces;
using SpotifyController.Core.Models;
using SpotifyController.Infrastructure.Discord;

namespace SpotifyController.Api.Controllers;

/// <summary>
/// Discord call control: REST commands, a browser event stream, and the endpoint the
/// agent on the PC dials into.
/// <para>
/// Every command runs through <see cref="ExecuteAsync{T}"/>, mirroring
/// <see cref="SpotifyControllerBase"/>: validate the session, execute, map each failure
/// to its own status code. No failure becomes a bare 500.
/// </para>
/// </summary>
[ApiController]
[Route("api/discord")]
public class DiscordController : ControllerBase
{
    private readonly IDiscordService DiscordService;
    private readonly IDiscordStateStream StateStream;
    private readonly IDiscordAgentLink AgentLink;
    private readonly ISessionManager SessionManager;
    private readonly DiscordAgentOptions Options;
    private readonly JsonSerializerOptions SerializerOptions;
    private readonly IHostEnvironment Environment;
    private readonly IHostApplicationLifetime Lifetime;
    private readonly ILogger<DiscordController> Logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordController"/> class.
    /// </summary>
    /// <param name="discordService">The Discord service.</param>
    /// <param name="stateStream">The live state feed.</param>
    /// <param name="agentLink">The agent link.</param>
    /// <param name="sessionManager">The session manager, for gating access.</param>
    /// <param name="options">The Discord agent options.</param>
    /// <param name="jsonOptions">MVC's JSON options, so pushed state matches REST responses exactly.</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="lifetime">The application lifetime; long-lived sockets end when it starts stopping.</param>
    /// <param name="logger">The logger instance.</param>
    public DiscordController(
        IDiscordService discordService,
        IDiscordStateStream stateStream,
        IDiscordAgentLink agentLink,
        ISessionManager sessionManager,
        IOptions<DiscordAgentOptions> options,
        IOptions<JsonOptions> jsonOptions,
        IHostEnvironment environment,
        IHostApplicationLifetime lifetime,
        ILogger<DiscordController> logger)
    {
        DiscordService = discordService;
        StateStream = stateStream;
        AgentLink = agentLink;
        SessionManager = sessionManager;
        Options = options.Value;
        SerializerOptions = jsonOptions.Value.JsonSerializerOptions;
        Environment = environment;
        Lifetime = lifetime;
        Logger = logger;
    }

    /// <summary>
    /// Gets the current call state and agent status.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The state.</returns>
    [HttpGet("state")]
    [ProducesResponseType<DiscordStateResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetState(CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.GetStateAsync(ct), Ok, cancellationToken);

    /// <summary>
    /// Answers (joins) a call.
    /// </summary>
    /// <param name="request">The call to join.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPost("answer")]
    public Task<IActionResult> Answer([FromBody] DiscordCallRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.AnswerCallAsync(request.ChannelId ?? string.Empty, ct), cancellationToken);

    /// <summary>
    /// Leaves the current call.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPost("leave")]
    public Task<IActionResult> Leave(CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.LeaveCallAsync(ct), cancellationToken);

    /// <summary>
    /// Dismisses a ringing call without joining it.
    /// </summary>
    /// <param name="request">The call to dismiss; an empty body dismisses whichever is ringing.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPost("incoming/dismiss")]
    public Task<IActionResult> DismissIncoming([FromBody] DiscordCallRequest? request, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.DismissIncomingCallAsync(request?.ChannelId, ct), cancellationToken);

    /// <summary>
    /// Mutes or unmutes the user's own microphone.
    /// </summary>
    /// <param name="value">True to mute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("self/mute")]
    public Task<IActionResult> SetSelfMute([FromQuery, BindRequired] bool value, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.SetSelfMuteAsync(value, ct), cancellationToken);

    /// <summary>
    /// Deafens or undeafens the user.
    /// </summary>
    /// <param name="value">True to deafen.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("self/deafen")]
    public Task<IActionResult> SetSelfDeafen([FromQuery, BindRequired] bool value, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.SetSelfDeafenAsync(value, ct), cancellationToken);

    /// <summary>
    /// Sets how loud the user hears one participant.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <param name="value">0–200; values outside the range are clamped.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("participants/{userId}/volume")]
    public Task<IActionResult> SetUserVolume(string userId, [FromQuery, BindRequired] int value, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.SetUserVolumeAsync(userId, value, ct), cancellationToken);

    /// <summary>
    /// Locally mutes or unmutes one participant.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <param name="value">True to mute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>204 No Content on success.</returns>
    [HttpPut("participants/{userId}/mute")]
    public Task<IActionResult> SetUserMute(string userId, [FromQuery, BindRequired] bool value, CancellationToken cancellationToken) =>
        ExecuteAsync(ct => DiscordService.SetUserMuteAsync(userId, value, ct), cancellationToken);

    /// <summary>
    /// The browser's event stream: a WebSocket that receives the whole
    /// <see cref="DiscordStateResponse"/> as <c>{"type":"state","state":…}</c> on connect
    /// and on every change.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Nothing once upgraded; an error status otherwise.</returns>
    [HttpGet("events")]
    public async Task<IActionResult> Events(CancellationToken cancellationToken)
    {
        if (!HttpContext.WebSockets.IsWebSocketRequest)
        {
            return BadRequest(new ApiErrorResponse { Error = "This endpoint requires a WebSocket." });
        }

        if (!HasSession())
        {
            return NoSessionResult();
        }

        if (!AgentEndpoints.IsAllowedOrigin(Request, Environment))
        {
            Logger.LogWarning("Rejected a Discord event stream from origin {Origin}", Request.Headers.Origin.ToString());
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse { Error = "Origin not allowed." });
        }

        using var socket = await HttpContext.WebSockets.AcceptWebSocketAsync();
        using var subscription = StateStream.Subscribe();

        // Ends on shutdown too: an open stream would otherwise hold the host for its full
        // shutdown timeout on every restart.
        using var relay = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, Lifetime.ApplicationStopping);
        await AgentEndpoints.RelayAsync(socket, subscription.Updates, SerializerOptions, relay.Token, Logger);
        return new EmptyResult();
    }

    /// <summary>
    /// The endpoint the Discord agent dials into. Requires the shared bearer token.
    /// </summary>
    /// <returns>Nothing once upgraded; an error status otherwise.</returns>
    [HttpGet("agent")]
    public async Task<IActionResult> ConnectAgent()
    {
        if (!Options.Enabled)
        {
            return DisabledResult();
        }

        if (!HttpContext.WebSockets.IsWebSocketRequest)
        {
            return BadRequest(new ApiErrorResponse { Error = "This endpoint requires a WebSocket." });
        }

        // Checked before the token, so a token sent in the clear is never accepted —
        // though by then it has crossed the network, which the log line says.
        if (Options.RequireHttps && !Request.IsHttps)
        {
            Logger.LogWarning(
                "Refused a plain-HTTP Discord agent connection from {RemoteAddress}; its token crossed the LAN unencrypted — use the wss:// endpoint",
                HttpContext.Connection.RemoteIpAddress);
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new ApiErrorResponse { Error = "The agent must connect over HTTPS.", Code = "DISCORD_AGENT_TLS_REQUIRED" });
        }

        if (!DiscordAgentLink.IsAuthorized(Request.Headers.Authorization.ToString(), Options.AgentToken))
        {
            Logger.LogWarning(
                "Rejected a Discord agent connection from {RemoteAddress}: invalid token",
                HttpContext.Connection.RemoteIpAddress);
            return Unauthorized(new ApiErrorResponse { Error = "Invalid agent token." });
        }

        using var socket = await HttpContext.WebSockets.AcceptWebSocketAsync();
        using var linkLifetime = CancellationTokenSource.CreateLinkedTokenSource(
            HttpContext.RequestAborted,
            Lifetime.ApplicationStopping);
        await AgentLink.RunAsync(socket, linkLifetime.Token);
        return new EmptyResult();
    }

    /// <summary>
    /// Runs a Discord operation behind the session gate and maps its failures.
    /// </summary>
    private async Task<IActionResult> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        Func<T, IActionResult> onSuccess,
        CancellationToken cancellationToken)
    {
        if (!HasSession())
        {
            return NoSessionResult();
        }

        try
        {
            return onSuccess(await operation(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (DiscordAgentException ex)
        {
            return MapFailure(ex);
        }
    }

    /// <summary>
    /// Runs a Discord command that produces no value; 204 on success.
    /// </summary>
    private Task<IActionResult> ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken)
    {
        return ExecuteAsync<object?>(
            async ct =>
            {
                await operation(ct);
                return null;
            },
            _ => NoContent(),
            cancellationToken);
    }

    /// <summary>
    /// Maps a Discord failure to a status code and a stable machine-readable code.
    /// </summary>
    private IActionResult MapFailure(DiscordAgentException exception)
    {
        var (status, code) = exception.Kind switch
        {
            DiscordFailureKind.Disabled => (StatusCodes.Status503ServiceUnavailable, "DISCORD_DISABLED"),
            DiscordFailureKind.AgentOffline => (StatusCodes.Status503ServiceUnavailable, "DISCORD_AGENT_OFFLINE"),
            DiscordFailureKind.AgentUnreachable => (StatusCodes.Status503ServiceUnavailable, "DISCORD_AGENT_UNREACHABLE"),
            DiscordFailureKind.DiscordNotRunning => (StatusCodes.Status503ServiceUnavailable, "DISCORD_NOT_RUNNING"),
            DiscordFailureKind.DiscordConnecting => (StatusCodes.Status503ServiceUnavailable, "DISCORD_CONNECTING"),
            DiscordFailureKind.ReauthorizationRequired => (StatusCodes.Status503ServiceUnavailable, "DISCORD_REAUTH_REQUIRED"),
            DiscordFailureKind.ScopeRevoked => (StatusCodes.Status503ServiceUnavailable, "DISCORD_SCOPE_REVOKED"),
            DiscordFailureKind.UserNotInCall => (StatusCodes.Status409Conflict, "DISCORD_USER_NOT_IN_CALL"),
            DiscordFailureKind.VoiceSettingsLocked => (StatusCodes.Status409Conflict, "DISCORD_VOICE_SETTINGS_LOCKED"),
            DiscordFailureKind.BadRequest => (StatusCodes.Status400BadRequest, "DISCORD_BAD_REQUEST"),
            DiscordFailureKind.Timeout => (StatusCodes.Status504GatewayTimeout, "DISCORD_TIMEOUT"),
            DiscordFailureKind.RpcError => (StatusCodes.Status502BadGateway, "DISCORD_RPC_ERROR"),
            _ => (StatusCodes.Status502BadGateway, "DISCORD_AGENT_ERROR")
        };

        Logger.LogInformation(
            "Discord request failed: {Kind} (RPC {RpcCode}) — {Message}",
            exception.Kind,
            exception.RpcCode,
            exception.Message);

        return StatusCode(status, new ApiErrorResponse { Error = exception.Message, Code = code });
    }

    /// <summary>
    /// Whether the request carries a live session; see <see cref="AgentEndpoints.HasSession"/>.
    /// </summary>
    private bool HasSession() => AgentEndpoints.HasSession(Request, SessionManager, Options.RequireSpotifySession);

    private IActionResult NoSessionResult()
    {
        return Unauthorized(new ApiErrorResponse { Error = "No active session." });
    }

    private IActionResult DisabledResult()
    {
        return StatusCode(
            StatusCodes.Status503ServiceUnavailable,
            new ApiErrorResponse { Error = "Discord control is not enabled.", Code = "DISCORD_DISABLED" });
    }
}
