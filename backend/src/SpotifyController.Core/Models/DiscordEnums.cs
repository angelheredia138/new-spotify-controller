using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpotifyController.Core.Models;

/// <summary>
/// Serializes an enum as a camelCase string, so the client can branch on
/// <c>"needsAuthorization"</c> rather than on a number that shifts if the enum is reordered.
/// </summary>
/// <typeparam name="TEnum">The enum type.</typeparam>
public sealed class CamelCaseEnumConverter<TEnum> : JsonStringEnumConverter<TEnum>
    where TEnum : struct, Enum
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CamelCaseEnumConverter{TEnum}"/> class.
    /// </summary>
    public CamelCaseEnumConverter()
        : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    {
    }
}

/// <summary>
/// The state of the link between the Pi and the Discord agent on the PC.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<DiscordAgentLinkState>))]
public enum DiscordAgentLinkState
{
    /// <summary>Discord control is not enabled in configuration.</summary>
    Disabled,

    /// <summary>
    /// The agent has not connected since startup, or disconnected cleanly — the agent
    /// was stopped.
    /// </summary>
    Offline,

    /// <summary>
    /// The agent stopped responding without disconnecting: the PC is asleep or off, the
    /// LAN dropped, or the agent crashed. From the Pi these are indistinguishable.
    /// </summary>
    Lost,

    /// <summary>The agent is connected.</summary>
    Connected
}

/// <summary>
/// The agent's view of the Discord desktop client.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<DiscordClientState>))]
public enum DiscordClientState
{
    /// <summary>Not yet known, or the agent is not connected.</summary>
    Unknown,

    /// <summary>Discord is not running on the PC.</summary>
    NotRunning,

    /// <summary>The agent is connecting to Discord.</summary>
    Connecting,

    /// <summary>The agent's grant is gone; someone must re-authorize on the PC.</summary>
    NeedsAuthorization,

    /// <summary>Discord refused the RPC scopes the agent depends on.</summary>
    ScopeRevoked,

    /// <summary>Connected and ready for commands.</summary>
    Ready
}

/// <summary>
/// Discord's voice connection state, from <c>VOICE_CONNECTION_STATUS</c>.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<DiscordConnectionState>))]
public enum DiscordConnectionState
{
    /// <summary>Not known — the agent or Discord is not connected, or Discord sent a state this enum does not have.</summary>
    Unknown,

    /// <summary>Not in a call.</summary>
    Disconnected,

    /// <summary>Joining: waiting for a voice server.</summary>
    AwaitingEndpoint,

    /// <summary>Joining: authenticating with the voice server.</summary>
    Authenticating,

    /// <summary>Joining: connecting to the voice server.</summary>
    Connecting,

    /// <summary>Connected to the voice server.</summary>
    Connected,

    /// <summary>The voice connection dropped.</summary>
    VoiceDisconnected,

    /// <summary>Joining: establishing the voice connection.</summary>
    VoiceConnecting,

    /// <summary>In the call, audio flowing.</summary>
    VoiceConnected,

    /// <summary>No route to the voice server.</summary>
    NoRoute,

    /// <summary>Joining: ICE negotiation.</summary>
    IceChecking
}
