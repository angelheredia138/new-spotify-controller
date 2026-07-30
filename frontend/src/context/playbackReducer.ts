import type { CurrentTrack, PlaylistSummary } from "../models/playback";
import { deriveProgressMs } from "../utils/progress";

/**
 * Window (ms) after a playback command during which a sync result must not
 * overwrite the optimistic local value. Spotify has typically not applied the
 * command yet, so an immediate sync reports the pre-command state.
 */
const COMMAND_SUPPRESSION_MS = 1_500;

/**
 * Consecutive syncs reporting *stopped with no track* before the UI clears the
 * displayed track. A single such sync is routine — it is what the inter-track
 * gap (204 No Content) looks like.
 */
const STOPPED_SYNC_THRESHOLD = 2;

/** The shape of the playback state managed by the context. */
export interface PlaybackState {
  currentTrack: CurrentTrack | null;
  isPlaying: boolean;
  shuffleState: boolean;
  /** Playback position (ms) as of `anchorAt`. Displayed progress is derived from this. */
  anchorProgressMs: number;
  /** `performance.now()` timestamp at which `anchorProgressMs` was captured. */
  anchorAt: number;
  durationMs: number;
  /** Volume reported by the server, or null until real volume data has arrived. */
  volumePercent: number | null;
  isLoading: boolean;
  error: string | null;
  playlists: PlaylistSummary[];
  selectedPlaylistId: string | null;
  playlistImageUrl: string | null;
  /** `performance.now()` before which sync results must not overwrite command state. */
  commandSuppressedUntil: number;
  /** Consecutive syncs that reported playback stopped with no current track. */
  stoppedSyncs: number;
}

/** Discriminated union action type tags for the playback reducer. */
export const PlaybackActionType = {
  SetLoading: "SET_LOADING",
  SyncState: "SYNC_STATE",
  SetPlaying: "SET_PLAYING",
  SetShuffle: "SET_SHUFFLE",
  SetProgress: "SET_PROGRESS",
  SetVolume: "SET_VOLUME",
  SetError: "SET_ERROR",
  ClearError: "CLEAR_ERROR",
  SetPlaylists: "SET_PLAYLISTS",
  SetSelectedPlaylist: "SET_SELECTED_PLAYLIST",
  SetPlaylistImage: "SET_PLAYLIST_IMAGE",
} as const;

/**
 * Actions that can be dispatched to update playback state.
 *
 * Actions that move the progress anchor carry `at` — the `performance.now()`
 * value captured by the caller — so the reducer stays pure.
 */
export type PlaybackAction =
  | { type: typeof PlaybackActionType.SetLoading; isLoading: boolean }
  | {
      type: typeof PlaybackActionType.SyncState;
      currentTrack: CurrentTrack | null;
      isPlaying: boolean;
      shuffleState: boolean;
      progressMs: number;
      durationMs: number;
      volumePercent: number | null;
      at: number;
    }
  | {
      type: typeof PlaybackActionType.SetPlaying;
      isPlaying: boolean;
      at: number;
    }
  | { type: typeof PlaybackActionType.SetShuffle; shuffleState: boolean }
  | {
      type: typeof PlaybackActionType.SetProgress;
      progressMs: number;
      at: number;
    }
  | { type: typeof PlaybackActionType.SetVolume; volumePercent: number }
  | { type: typeof PlaybackActionType.SetError; error: string }
  | { type: typeof PlaybackActionType.ClearError }
  | {
      type: typeof PlaybackActionType.SetPlaylists;
      playlists: PlaylistSummary[];
    }
  | {
      type: typeof PlaybackActionType.SetSelectedPlaylist;
      selectedPlaylistId: string | null;
    }
  | {
      type: typeof PlaybackActionType.SetPlaylistImage;
      playlistImageUrl: string | null;
    };

export const initialPlaybackState: PlaybackState = {
  currentTrack: null,
  isPlaying: false,
  shuffleState: false,
  anchorProgressMs: 0,
  anchorAt: 0,
  durationMs: 0,
  volumePercent: null,
  isLoading: true,
  error: null,
  playlists: [],
  selectedPlaylistId: null,
  playlistImageUrl: null,
  commandSuppressedUntil: 0,
  stoppedSyncs: 0,
};

/**
 * Applies a server sync to the playback state.
 *
 * Two things make this more than a straight overwrite: a transiently missing
 * track must not blank the UI, and a just-issued command must not be reverted
 * by a sync that Spotify answered before it applied the command.
 */
function applySyncState(
  state: PlaybackState,
  action: Extract<
    PlaybackAction,
    { type: typeof PlaybackActionType.SyncState }
  >,
): PlaybackState {
  // A missing track is transient far more often than it is real: Spotify sends
  // 204 during the inter-track gap and omits `item` for the whole of an ad
  // break. Only "stopped *and* no track", seen twice in a row, is genuinely
  // nothing playing — an ad still reports is_playing, so the last known track
  // is held for as long as the break lasts.
  const trackMissing = action.currentTrack === null;
  const stoppedSyncs =
    trackMissing && !action.isPlaying ? state.stoppedSyncs + 1 : 0;
  const retainTrack =
    trackMissing &&
    state.currentTrack !== null &&
    stoppedSyncs < STOPPED_SYNC_THRESHOLD;

  let currentTrack: CurrentTrack | null;
  if (!trackMissing) {
    currentTrack = action.currentTrack;
  } else {
    currentTrack = retainTrack ? state.currentTrack : null;
  }

  // A different trackId is authoritative — it always wins over suppression.
  const trackChanged =
    (currentTrack?.trackId ?? null) !== (state.currentTrack?.trackId ?? null);
  const suppressed = !trackChanged && action.at < state.commandSuppressedUntil;

  // While the last known track is retained through a gap or ad, freeze the
  // progress display rather than showing the gap's own position.
  const keepLocalProgress = suppressed || retainTrack;

  return {
    ...state,
    currentTrack,
    isPlaying: suppressed ? state.isPlaying : action.isPlaying,
    shuffleState: action.shuffleState,
    anchorProgressMs: keepLocalProgress
      ? state.anchorProgressMs
      : action.progressMs,
    anchorAt: keepLocalProgress ? state.anchorAt : action.at,
    durationMs: retainTrack ? state.durationMs : action.durationMs,
    volumePercent: action.volumePercent ?? state.volumePercent,
    isLoading: false,
    error: null,
    commandSuppressedUntil: suppressed ? state.commandSuppressedUntil : 0,
    stoppedSyncs,
  };
}

export function playbackReducer(
  state: PlaybackState,
  action: PlaybackAction,
): PlaybackState {
  switch (action.type) {
    case PlaybackActionType.SetLoading:
      return { ...state, isLoading: action.isLoading };
    case PlaybackActionType.SyncState:
      return applySyncState(state, action);
    case PlaybackActionType.SetPlaying:
      return {
        ...state,
        isPlaying: action.isPlaying,
        // Re-anchor so a pause freezes at the position currently displayed.
        anchorProgressMs: deriveProgressMs(state, action.at),
        anchorAt: action.at,
        commandSuppressedUntil: action.at + COMMAND_SUPPRESSION_MS,
      };
    case PlaybackActionType.SetShuffle:
      return { ...state, shuffleState: action.shuffleState };
    case PlaybackActionType.SetProgress:
      return {
        ...state,
        anchorProgressMs: action.progressMs,
        anchorAt: action.at,
        commandSuppressedUntil: action.at + COMMAND_SUPPRESSION_MS,
      };
    case PlaybackActionType.SetVolume:
      return { ...state, volumePercent: action.volumePercent };
    case PlaybackActionType.SetError:
      return { ...state, error: action.error, isLoading: false };
    case PlaybackActionType.ClearError:
      return { ...state, error: null };
    case PlaybackActionType.SetPlaylists:
      return { ...state, playlists: action.playlists };
    case PlaybackActionType.SetSelectedPlaylist:
      return { ...state, selectedPlaylistId: action.selectedPlaylistId };
    case PlaybackActionType.SetPlaylistImage:
      return { ...state, playlistImageUrl: action.playlistImageUrl };
    default:
      return state;
  }
}

