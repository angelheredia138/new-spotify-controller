namespace SpotifyController.Core.Exceptions;

/// <summary>
/// Why a Discord command failed.
/// </summary>
public enum DiscordFailureKind
{
    /// <summary>Discord control is disabled in configuration.</summary>
    Disabled,

    /// <summary>The agent is not connected and disconnected cleanly — it is not running.</summary>
    AgentOffline,

    /// <summary>The agent stopped responding: the PC is asleep or off, or the LAN dropped.</summary>
    AgentUnreachable,

    /// <summary>Discord is not running on the PC.</summary>
    DiscordNotRunning,

    /// <summary>The agent is still connecting to Discord.</summary>
    DiscordConnecting,

    /// <summary>The agent's grant is gone; someone must re-authorize on the PC.</summary>
    ReauthorizationRequired,

    /// <summary>Discord refused the RPC scopes the agent depends on.</summary>
    ScopeRevoked,

    /// <summary>The target user is not in the current call (RPC error 4010).</summary>
    UserNotInCall,

    /// <summary>Another RPC application holds Discord's voice-settings lock.</summary>
    VoiceSettingsLocked,

    /// <summary>The request was malformed.</summary>
    BadRequest,

    /// <summary>The agent or Discord did not answer in time.</summary>
    Timeout,

    /// <summary>Discord refused the command for another reason.</summary>
    RpcError,

    /// <summary>The agent failed internally.</summary>
    AgentError
}

/// <summary>
/// Thrown when a Discord command cannot be completed.
/// <para>
/// Carries a <see cref="Kind"/> so that each failure maps to its own status code and
/// message. The audit's P1-20 lesson applies directly: a user who left the call
/// (<c>4010</c>) is a conflict, not an authorization failure, and treating every error
/// alike would send the user to re-authorize for no reason.
/// </para>
/// </summary>
public class DiscordAgentException : Exception
{
    /// <summary>
    /// Why the command failed.
    /// </summary>
    public DiscordFailureKind Kind { get; }

    /// <summary>
    /// Discord's RPC error code, when Discord itself refused the command.
    /// </summary>
    public int? RpcCode { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordAgentException"/> class.
    /// </summary>
    /// <param name="kind">Why the command failed.</param>
    /// <param name="message">A human-readable description, suitable for display.</param>
    /// <param name="rpcCode">Discord's RPC error code, if any.</param>
    public DiscordAgentException(DiscordFailureKind kind, string message, int? rpcCode = null)
        : base(message)
    {
        Kind = kind;
        RpcCode = rpcCode;
    }
}
