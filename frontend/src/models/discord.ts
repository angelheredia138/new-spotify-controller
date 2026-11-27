// Models for Discord call control. These mirror the backend's DiscordStateResponse
// exactly; enum values arrive as camelCase strings.

/** The link between the Pi and the Discord agent on the PC. */
export type DiscordAgentLinkState = "disabled" | "offline" | "lost" | "connected";

/** The agent's view of the Discord desktop client. */
export type DiscordClientState =
  | "unknown"
  | "notRunning"
  | "connecting"
  | "needsAuthorization"
  | "scopeRevoked"
  | "ready";

/** Discord's voice connection state. */
export type DiscordConnectionState =
  | "unknown"
  | "disconnected"
  | "awaitingEndpoint"
  | "authenticating"
  | "connecting"
  | "connected"
  | "voiceDisconnected"
  | "voiceConnecting"
  | "voiceConnected"
  | "noRoute"
  | "iceChecking";

/** A Discord user. */
export interface DiscordUser {
  id: string;
  username: string;
  displayName: string;
  avatarUrl: string | null;
}

/** The agent link and Discord client status. */
export interface DiscordAgentStatus {
  link: DiscordAgentLinkState;
  discord: DiscordClientState;
  lastSeenAt: string | null;
  user: DiscordUser | null;
}

/** One person in the call. */
export interface DiscordParticipant {
  user: DiscordUser;
  /** The user themselves — per-person controls do not apply. */
  isSelf: boolean;
  /** How loud the user hears them, 0–200 (100 is normal). May be fractional. */
  volume: number;
  /** Locally muted: only the user stops hearing them. */
  isMuted: boolean;
  isSelfMuted: boolean;
  isSelfDeafened: boolean;
  isSpeaking: boolean;
}

/** The call the user is in. */
export interface DiscordCall {
  channelId: string;
  /** 1 = DM, 3 = group DM, 2 = server voice channel. */
  channelType: number;
  name: string | null;
  participants: DiscordParticipant[];
}

/** A ringing call. */
export interface DiscordIncomingCall {
  channelId: string;
  caller: DiscordUser;
  receivedAt: string;
}

/** Everything needed to render Discord call control. */
export interface DiscordState {
  agent: DiscordAgentStatus;
  /** True when the agent is not connected: everything else is last-known. */
  isStale: boolean;
  /** Null when unknown. */
  selfMute: boolean | null;
  /** Null when unknown. Deafened implies muted. */
  selfDeaf: boolean | null;
  connectionState: DiscordConnectionState;
  call: DiscordCall | null;
  incomingCall: DiscordIncomingCall | null;
}

/** A message on the /api/discord/events stream. */
export interface DiscordEventMessage {
  type: "state";
  state: DiscordState;
}

/** The volume range Discord accepts for a participant. */
export const DISCORD_MAX_VOLUME = 200;

/** Machine-readable codes the backend attaches to Discord error responses. */
export const DiscordErrorCode = {
  Disabled: "DISCORD_DISABLED",
  AgentOffline: "DISCORD_AGENT_OFFLINE",
  AgentUnreachable: "DISCORD_AGENT_UNREACHABLE",
  NotRunning: "DISCORD_NOT_RUNNING",
  Connecting: "DISCORD_CONNECTING",
  ReauthRequired: "DISCORD_REAUTH_REQUIRED",
  ScopeRevoked: "DISCORD_SCOPE_REVOKED",
  UserNotInCall: "DISCORD_USER_NOT_IN_CALL",
  VoiceSettingsLocked: "DISCORD_VOICE_SETTINGS_LOCKED",
} as const;
