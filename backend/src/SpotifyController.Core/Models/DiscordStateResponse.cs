namespace SpotifyController.Core.Models;

/// <summary>
/// Everything the client needs to render Discord call control, in one object. Returned
/// by <c>GET /api/discord/state</c> and pushed whole over <c>/api/discord/events</c>
/// whenever anything changes.
/// </summary>
public class DiscordStateResponse
{
    /// <summary>
    /// The agent link and Discord client status.
    /// </summary>
    public DiscordAgentStatus Agent { get; set; } = new();

    /// <summary>
    /// True when the agent is not connected: everything below is the last known state,
    /// which must be shown greyed out — never as live.
    /// </summary>
    public bool IsStale { get; set; }

    /// <summary>
    /// Whether the user's own microphone is muted; null if unknown.
    /// </summary>
    public bool? SelfMute { get; set; }

    /// <summary>
    /// Whether the user is deafened; null if unknown.
    /// </summary>
    public bool? SelfDeaf { get; set; }

    /// <summary>
    /// The voice connection state.
    /// </summary>
    public DiscordConnectionState ConnectionState { get; set; } = DiscordConnectionState.Unknown;

    /// <summary>
    /// The current call, or null when not in one.
    /// </summary>
    public DiscordCall? Call { get; set; }

    /// <summary>
    /// The ringing call, or null when nothing is ringing.
    /// </summary>
    public DiscordIncomingCall? IncomingCall { get; set; }

    /// <summary>
    /// DM and group calls going on without the user: ones they left, missed or ignored.
    /// Discord reports nothing when someone rings the user back into one, so these are
    /// how the kiosk offers a way back in. Most recent first.
    /// </summary>
    public List<DiscordOngoingCall> OngoingCalls { get; set; } = new();

    /// <summary>
    /// The last few messages Discord raised a desktop notification for, most recent first.
    /// The kiosk shows each one it has not seen before as a toast.
    /// </summary>
    public List<DiscordNotification> Notifications { get; set; } = new();
}

/// <summary>
/// The state of the agent link and of the Discord client behind it.
/// </summary>
public class DiscordAgentStatus
{
    /// <summary>
    /// The link between the Pi and the agent.
    /// </summary>
    public DiscordAgentLinkState Link { get; set; } = DiscordAgentLinkState.Offline;

    /// <summary>
    /// The Discord client, as last reported by the agent.
    /// </summary>
    public DiscordClientState Discord { get; set; } = DiscordClientState.Unknown;

    /// <summary>
    /// When anything was last received from the agent, or null if never.
    /// </summary>
    public DateTimeOffset? LastSeenAt { get; set; }

    /// <summary>
    /// The Discord user the agent is authenticated as, when known.
    /// </summary>
    public DiscordUser? User { get; set; }
}

/// <summary>
/// A Discord user.
/// </summary>
public class DiscordUser
{
    /// <summary>
    /// The user's ID.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The user's unique username.
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// The name to display.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// An avatar image URL.
    /// </summary>
    public string? AvatarUrl { get; set; }
}

/// <summary>
/// The call the user is in.
/// </summary>
public class DiscordCall
{
    /// <summary>
    /// The call's channel ID.
    /// </summary>
    public string ChannelId { get; set; } = string.Empty;

    /// <summary>
    /// Discord's channel type: 1 is a DM, 3 a group DM, 2 a server voice channel.
    /// </summary>
    public int ChannelType { get; set; }

    /// <summary>
    /// The channel's name, if it has one. DMs usually do not.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Everyone in the call, the user first.
    /// </summary>
    public List<DiscordParticipant> Participants { get; set; } = new();
}

/// <summary>
/// One person in the call.
/// </summary>
public class DiscordParticipant
{
    /// <summary>
    /// Who they are.
    /// </summary>
    public DiscordUser User { get; set; } = new();

    /// <summary>
    /// Whether this is the user themselves. Per-user volume and mute do not apply.
    /// </summary>
    public bool IsSelf { get; set; }

    /// <summary>
    /// How loud the user hears them, 0–200 (100 is normal).
    /// </summary>
    public double Volume { get; set; }

    /// <summary>
    /// Locally muted: the user does not hear them. Nobody else is affected.
    /// </summary>
    public bool IsMuted { get; set; }

    /// <summary>
    /// They have muted their own microphone.
    /// </summary>
    public bool IsSelfMuted { get; set; }

    /// <summary>
    /// They have deafened themselves.
    /// </summary>
    public bool IsSelfDeafened { get; set; }

    /// <summary>
    /// Whether they are speaking right now.
    /// </summary>
    public bool IsSpeaking { get; set; }
}

/// <summary>
/// A ringing call.
/// </summary>
public class DiscordIncomingCall
{
    /// <summary>
    /// The channel to pass to <c>POST /api/discord/answer</c>.
    /// </summary>
    public string ChannelId { get; set; } = string.Empty;

    /// <summary>
    /// Who is calling.
    /// </summary>
    public DiscordUser Caller { get; set; } = new();

    /// <summary>
    /// When the ring was detected.
    /// </summary>
    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>
    /// 1 = DM, 3 = group DM; null until the agent has read the channel.
    /// </summary>
    public int? ChannelType { get; set; }

    /// <summary>
    /// The group's own name; null for DMs and unnamed groups.
    /// </summary>
    public string? ChannelName { get; set; }
}

/// <summary>
/// A DM or group call going on without the user.
/// </summary>
public class DiscordOngoingCall
{
    /// <summary>
    /// The channel to pass to <c>POST /api/discord/answer</c> to join it.
    /// </summary>
    public string ChannelId { get; set; } = string.Empty;

    /// <summary>
    /// 1 = DM, 3 = group DM.
    /// </summary>
    public int ChannelType { get; set; }

    /// <summary>
    /// The group's own name; null for DMs and unnamed groups.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Who is in it, never including the user.
    /// </summary>
    public List<DiscordUser> Participants { get; set; } = new();
}

/// <summary>
/// A message Discord raised a desktop notification for.
/// </summary>
public class DiscordNotification
{
    /// <summary>
    /// The message's ID. Unique: the kiosk shows each message once.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Where it was posted.
    /// </summary>
    public string ChannelId { get; set; } = string.Empty;

    /// <summary>
    /// The server, or null for DMs and groups.
    /// </summary>
    public string? GuildId { get; set; }

    /// <summary>
    /// Who wrote it.
    /// </summary>
    public DiscordUser Author { get; set; } = new();

    /// <summary>
    /// Discord's notification title: the author, then the group or channel in brackets.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Discord's notification text.
    /// </summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// Images, GIFs and videos from the message, in order.
    /// </summary>
    public List<DiscordMessageMedia> Media { get; set; } = new();

    /// <summary>
    /// When the agent saw it.
    /// </summary>
    public DateTimeOffset ReceivedAt { get; set; }
}

/// <summary>
/// One image or video in a message.
/// </summary>
public class DiscordMessageMedia
{
    /// <summary>
    /// <c>image</c> (still or animated) or <c>video</c> (played muted and looping, which is
    /// how Discord sends Tenor and Giphy GIFs).
    /// </summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>
    /// Where to load it from: https, on Discord's own or a well-known GIF host.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// A still to show while a video loads, or null.
    /// </summary>
    public string? PosterUrl { get; set; }

    /// <summary>
    /// Width in pixels, if known.
    /// </summary>
    public int? Width { get; set; }

    /// <summary>
    /// Height in pixels, if known.
    /// </summary>
    public int? Height { get; set; }

    /// <summary>
    /// Marked as a spoiler: shown blurred until tapped.
    /// </summary>
    public bool IsSpoiler { get; set; }
}
