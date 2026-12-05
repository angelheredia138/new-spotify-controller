import type { PcAudio, PcAudioOutput, PcMedia, PcState } from "../models/pc";

/**
 * PC UI state. As with Discord, `server` is only ever replaced whole by a push;
 * commands never write it.
 */
export interface PcUiState {
  /** The last pushed state, or null before the first push. */
  server: PcState | null;
  /** Whether the event stream is open. */
  isSocketOpen: boolean;
  /** A command failure worth showing, or null. */
  error: string | null;
}

/** Action type tags for the PC reducer. */
export const PcActionType = {
  StateReceived: "PC_STATE_RECEIVED",
  SocketChanged: "PC_SOCKET_CHANGED",
  SetError: "PC_SET_ERROR",
  ClearError: "PC_CLEAR_ERROR",
  Reset: "PC_RESET",
} as const;

/** Actions that update PC state. */
export type PcAction =
  | { type: typeof PcActionType.StateReceived; state: PcState }
  | { type: typeof PcActionType.SocketChanged; isOpen: boolean }
  | { type: typeof PcActionType.SetError; error: string }
  | { type: typeof PcActionType.ClearError }
  | { type: typeof PcActionType.Reset };

/** The state before anything has been received. */
export const initialPcState: PcUiState = { server: null, isSocketOpen: false, error: null };

/** Reducer for PC UI state. */
export function pcReducer(state: PcUiState, action: PcAction): PcUiState {
  switch (action.type) {
    case PcActionType.StateReceived:
      return { ...state, server: action.state };
    case PcActionType.SocketChanged:
      return { ...state, isSocketOpen: action.isOpen };
    case PcActionType.SetError:
      return { ...state, error: action.error };
    case PcActionType.ClearError:
      return { ...state, error: null };
    case PcActionType.Reset:
      return initialPcState;
    default:
      return state;
  }
}

/** What the components render from. */
export interface PcView {
  /** The PC link is switched off on the Pi. */
  isDisabled: boolean;
  /** Live: the stream is open, the agent connected and its state current. */
  isLive: boolean;
  /** Why the PC isn't live, short enough for a tile; null when it is. */
  status: string | null;
  /** The last known audio, live or not; null if never known. */
  audio: PcAudio | null;
  /** What's playing; only ever set while live. */
  media: PcMedia | null;
}

/**
 * Says why the PC isn't live, in a few words: each cause has a different fix.
 */
export function describePcStatus(state: PcState | null, isSocketOpen: boolean): string | null {
  if (!isSocketOpen) {
    return "Reconnecting…";
  }

  if (!state) {
    return "Connecting…";
  }

  switch (state.agent.link) {
    case "disabled":
      return "Not set up";
    case "offline":
      return "PC agent off";
    case "lost":
      return "PC asleep or off";
    case "connected":
      return state.isStale ? "Syncing…" : null;
  }
}

/** Derives what the components render from the reducer state. */
export function selectPcView(state: PcUiState): PcView {
  const server = state.server;
  const status = describePcStatus(server, state.isSocketOpen);
  const isLive = status === null;

  return {
    isDisabled: server?.agent.link === "disabled",
    isLive,
    status,
    audio: server?.audio ?? null,
    media: isLive ? (server?.media ?? null) : null,
  };
}

/**
 * A short name for an output: its configured label, else Windows' name without the
 * adapter in brackets ("Headphones (High Definition Audio Device)" → "Headphones").
 */
export function outputName(output: PcAudioOutput): string {
  if (output.label) {
    return output.label;
  }

  const short = output.name.replace(/\s*\([^)]*\)\s*$/, "").trim();
  return short || output.name;
}

/** The default output, if there is one. */
export function currentOutput(audio: PcAudio | null): PcAudioOutput | null {
  return audio?.outputs.find((o) => o.isDefault) ?? null;
}

/**
 * The output one tap switches to. The labelled outputs are the pair (or more) the
 * switch cycles through; from anywhere else it goes to the first of them. With no
 * labels at all it cycles through every output.
 */
export function nextOutput(audio: PcAudio | null): PcAudioOutput | null {
  if (!audio || audio.outputs.length === 0) {
    return null;
  }

  const labelled = audio.outputs.filter((o) => o.label);
  const cycle = labelled.length >= 2 ? labelled : audio.outputs;
  if (cycle.length < 2) {
    return null;
  }

  const index = cycle.findIndex((o) => o.isDefault);
  return index < 0 ? cycle[0] : cycle[(index + 1) % cycle.length];
}

/** Which source the home now-playing bar shows. */
export type NowPlayingSource = "pc" | "spotify" | null;

/**
 * Picks the home bar's source. Spotify keeps its rich player whenever it's the one
 * playing (or the PC's session is Spotify itself). Another app on the PC wins while it
 * plays and Spotify doesn't; a paused one shows only when Spotify has nothing.
 */
export function chooseNowPlaying(
  pcMedia: PcMedia | null,
  hasSpotifyTrack: boolean,
  isSpotifyPlaying: boolean,
): NowPlayingSource {
  const other = pcMedia && !pcMedia.isSpotify ? pcMedia : null;

  if (other?.isPlaying && !isSpotifyPlaying) {
    return "pc";
  }

  if (hasSpotifyTrack) {
    return "spotify";
  }

  return other ? "pc" : null;
}
