namespace DiscordAgent.Rpc;

/// <summary>
/// The Discord RPC command names this agent uses.
/// </summary>
public static class RpcCommands
{
    /// <summary>The <c>cmd</c> of every unsolicited event.</summary>
    public const string Dispatch = "DISPATCH";

    /// <summary>Starts the OAuth2 consent flow; returns a code.</summary>
    public const string Authorize = "AUTHORIZE";

    /// <summary>Authenticates the connection with an access token.</summary>
    public const string Authenticate = "AUTHENTICATE";

    /// <summary>Subscribes to an event.</summary>
    public const string Subscribe = "SUBSCRIBE";

    /// <summary>Unsubscribes from an event.</summary>
    public const string Unsubscribe = "UNSUBSCRIBE";

    /// <summary>Reads self mute, deafen and audio settings.</summary>
    public const string GetVoiceSettings = "GET_VOICE_SETTINGS";

    /// <summary>Writes self mute or deafen. Pass only the fields being changed.</summary>
    public const string SetVoiceSettings = "SET_VOICE_SETTINGS";

    /// <summary>Returns the current call and its voice states, or null.</summary>
    public const string GetSelectedVoiceChannel = "GET_SELECTED_VOICE_CHANNEL";

    /// <summary>Reads any channel: its name, type and who is in its call.</summary>
    public const string GetChannel = "GET_CHANNEL";

    /// <summary>Joins a call; <c>channel_id: null</c> leaves.</summary>
    public const string SelectVoiceChannel = "SELECT_VOICE_CHANNEL";

    /// <summary>Per-user local volume and mute, for users in the current call only.</summary>
    public const string SetUserVoiceSettings = "SET_USER_VOICE_SETTINGS";
}

/// <summary>
/// The Discord RPC event names this agent uses.
/// </summary>
public static class RpcEvents
{
    /// <summary>Sent once after the handshake.</summary>
    public const string Ready = "READY";

    /// <summary>The <c>evt</c> of a failed command's response.</summary>
    public const string Error = "ERROR";

    /// <summary>Desktop notifications, including incoming calls (<c>message.type == 3</c>).</summary>
    public const string NotificationCreate = "NOTIFICATION_CREATE";

    /// <summary>The user joined or left a call.</summary>
    public const string VoiceChannelSelect = "VOICE_CHANNEL_SELECT";

    /// <summary>Voice connection state; repeats every ~5 s while connected.</summary>
    public const string VoiceConnectionStatus = "VOICE_CONNECTION_STATUS";

    /// <summary>Self mute, deafen or audio settings changed.</summary>
    public const string VoiceSettingsUpdate = "VOICE_SETTINGS_UPDATE";

    /// <summary>Someone joined the subscribed channel.</summary>
    public const string VoiceStateCreate = "VOICE_STATE_CREATE";

    /// <summary>Someone's voice state changed in the subscribed channel.</summary>
    public const string VoiceStateUpdate = "VOICE_STATE_UPDATE";

    /// <summary>Someone left the subscribed channel.</summary>
    public const string VoiceStateDelete = "VOICE_STATE_DELETE";

    /// <summary>Someone in the subscribed channel started speaking.</summary>
    public const string SpeakingStart = "SPEAKING_START";

    /// <summary>Someone in the subscribed channel stopped speaking.</summary>
    public const string SpeakingStop = "SPEAKING_STOP";

    /// <summary>
    /// A message was posted in the subscribed channel. Needs <c>messages.read</c>. Unlike
    /// <see cref="NotificationCreate"/>, it arrives while the Discord window is focused.
    /// </summary>
    public const string MessageCreate = "MESSAGE_CREATE";

    /// <summary>
    /// A message in the subscribed channel changed. Needs <c>messages.read</c>. Discord
    /// sends a GIF picked from its picker as a bare link and attaches the GIF's embed a
    /// moment later, when its servers have fetched it; this is when that embed arrives.
    /// </summary>
    public const string MessageUpdate = "MESSAGE_UPDATE";

    /// <summary>The per-channel message events, which share <c>messages.read</c>.</summary>
    public static readonly IReadOnlyList<string> Messages = new[] { MessageCreate, MessageUpdate };

    /// <summary>
    /// Events that need no arguments and stay subscribed for the life of the connection.
    /// </summary>
    public static readonly IReadOnlyList<string> Passive = new[]
    {
        NotificationCreate,
        VoiceChannelSelect,
        VoiceConnectionStatus,
        VoiceSettingsUpdate
    };

    /// <summary>
    /// Who is in a call the user is not in (ringing, left, missed or ignored). Speaking is
    /// left out: nothing shows it for those calls.
    /// </summary>
    public static readonly IReadOnlyList<string> VoiceStates = new[]
    {
        VoiceStateCreate,
        VoiceStateUpdate,
        VoiceStateDelete
    };

    /// <summary>
    /// Everything for the call the user is in.
    /// </summary>
    public static readonly IReadOnlyList<string> PerChannel = new[]
    {
        VoiceStateCreate,
        VoiceStateUpdate,
        VoiceStateDelete,
        SpeakingStart,
        SpeakingStop
    };
}
