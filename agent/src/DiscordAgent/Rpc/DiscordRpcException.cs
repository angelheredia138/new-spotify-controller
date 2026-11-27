using System.Text.Json;

namespace DiscordAgent.Rpc;

/// <summary>
/// Thrown when Discord answers a command with an <c>ERROR</c> frame, or closes the
/// connection with a code.
/// <para>
/// These are ordinary protocol responses, not transport failures: an <c>ERROR</c> frame
/// leaves the connection perfectly usable. Keeping the code lets callers tell a user who
/// has left the call (<c>4010</c>) from a missing scope (<c>4006</c>).
/// </para>
/// </summary>
public class DiscordRpcException : Exception
{
    /// <summary>Invalid client ID, or a bad argument such as a volume above 200.</summary>
    public const int InvalidPayloadCode = 4000;

    /// <summary>Not authenticated, or the command needs a scope the token lacks.</summary>
    public const int NotAuthenticatedCode = 4006;

    /// <summary>The user ID is not in the current call.</summary>
    public const int InvalidUserCode = 4010;

    /// <summary>
    /// Discord's numeric error code.
    /// </summary>
    public int Code { get; }

    /// <summary>
    /// The command that failed, or null for a connection close.
    /// </summary>
    public string? Command { get; }

    /// <summary>
    /// Whether the target user is not in the current call.
    /// </summary>
    public bool IsInvalidUser => Code == InvalidUserCode;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordRpcException"/> class.
    /// </summary>
    /// <param name="code">Discord's numeric error code.</param>
    /// <param name="message">Discord's error message.</param>
    /// <param name="command">The command that failed, if any.</param>
    public DiscordRpcException(int code, string message, string? command = null)
        : base(command == null ? $"Discord error {code}: {message}" : $"{command} failed with Discord error {code}: {message}")
    {
        Code = code;
        Command = command;
        RpcMessage = message;
    }

    /// <summary>
    /// Discord's error message, without the command prefix.
    /// </summary>
    public string RpcMessage { get; }

    /// <summary>
    /// Builds an exception from the <c>data</c> of an <c>ERROR</c> frame or a close frame.
    /// </summary>
    /// <param name="data">An object with <c>code</c> and <c>message</c>.</param>
    /// <param name="command">The command that failed, if any.</param>
    /// <returns>The exception.</returns>
    public static DiscordRpcException FromPayload(JsonElement data, string? command)
    {
        var code = data.ValueKind == JsonValueKind.Object
                   && data.TryGetProperty("code", out var codeElement)
                   && codeElement.TryGetInt32(out var parsed)
            ? parsed
            : 0;

        var message = data.ValueKind == JsonValueKind.Object
                      && data.TryGetProperty("message", out var messageElement)
                      && messageElement.ValueKind == JsonValueKind.String
            ? messageElement.GetString() ?? string.Empty
            : string.Empty;

        return new DiscordRpcException(code, message, command);
    }
}

/// <summary>
/// Thrown to pending commands when the pipe to Discord closes underneath them.
/// </summary>
public class DiscordRpcDisconnectedException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DiscordRpcDisconnectedException"/> class.
    /// </summary>
    /// <param name="message">A description of the disconnect.</param>
    /// <param name="innerException">The underlying failure, if any.</param>
    public DiscordRpcDisconnectedException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
