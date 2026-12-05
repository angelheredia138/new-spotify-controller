// Models for the PC itself. These mirror the backend's PcStateResponse exactly; enum
// values arrive as camelCase strings.

import type { DiscordAgentLinkState } from "./discord";

/** The link between the Pi and the agent on the PC (shared with Discord). */
export type PcLinkState = DiscordAgentLinkState;

/** One output device. */
export interface PcAudioOutput {
  /** Windows' endpoint ID; pass it back to switch to this output. */
  id: string;
  /** Windows' name, such as "Headphones (High Definition Audio Device)". */
  name: string;
  /** The short name configured on the PC, such as "Speakers"; null if none. */
  label: string | null;
  isDefault: boolean;
}

/** The PC's outputs and master volume. */
export interface PcAudio {
  /** Labelled outputs first, in the PC's configured order. */
  outputs: PcAudioOutput[];
  /** The default output's master volume, 0–100. */
  volume: number;
  isMuted: boolean;
}

/** What's playing on the PC, in any app. */
export interface PcMedia {
  /** The app's name, such as "Chrome". */
  appName: string;
  title: string;
  artist: string | null;
  albumTitle: string | null;
  isPlaying: boolean;
  canPlayPause: boolean;
  canNext: boolean;
  canPrevious: boolean;
  /** The Spotify app: the kiosk uses Spotify's own, richer state instead. */
  isSpotify: boolean;
  /** A path on the Pi, versioned by content; null if none. */
  artworkUrl: string | null;
}

/** One app in the mixer. */
export interface PcAudioSession {
  id: string;
  name: string;
  /** 0–100. */
  volume: number;
  isMuted: boolean;
  /** Making sound right now. */
  isActive: boolean;
}

/** The whole PC state, as pushed on /api/pc/events. */
export interface PcState {
  agent: {
    link: PcLinkState;
    lastSeenAt: string | null;
  };
  /** Last known rather than live: never show it as live. */
  isStale: boolean;
  audio: PcAudio | null;
  /** Null when nothing is playing, or the PC isn't connected. */
  media: PcMedia | null;
}

/** A message on the PC event stream. */
export interface PcEventMessage {
  type: "state";
  state: PcState;
}

/** Stable error codes on failed PC commands. */
export const PcErrorCode = {
  Disabled: "PC_DISABLED",
  AgentOffline: "PC_AGENT_OFFLINE",
  Unreachable: "PC_UNREACHABLE",
  Timeout: "PC_TIMEOUT",
  BadRequest: "PC_BAD_REQUEST",
  AudioUnavailable: "PC_AUDIO_UNAVAILABLE",
  MediaUnavailable: "PC_MEDIA_UNAVAILABLE",
  NotFound: "PC_NOT_FOUND",
} as const;
