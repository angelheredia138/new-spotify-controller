import {
  createContext,
  useContext,
  useReducer,
  useCallback,
  type ReactNode,
} from "react";
import type { CurrentTrack } from "../models/playback";
import * as spotifyService from "../services/spotifyService";

/** The shape of the playback state managed by the context. */
interface PlaybackState {
  currentTrack: CurrentTrack | null;
  isPlaying: boolean;
  shuffleState: boolean;
  isLoading: boolean;
  error: string | null;
}

/** Discriminated union action type tags for the playback reducer. */
const PlaybackActionType = {
  SetLoading: "SET_LOADING",
  SyncState: "SYNC_STATE",
  SetPlaying: "SET_PLAYING",
  SetShuffle: "SET_SHUFFLE",
  SetTrack: "SET_TRACK",
  SetError: "SET_ERROR",
  ClearError: "CLEAR_ERROR",
} as const;

/** Actions that can be dispatched to update playback state. */
type PlaybackAction =
  | { type: typeof PlaybackActionType.SetLoading; isLoading: boolean }
  | {
      type: typeof PlaybackActionType.SyncState;
      currentTrack: CurrentTrack | null;
      isPlaying: boolean;
      shuffleState: boolean;
    }
  | { type: typeof PlaybackActionType.SetPlaying; isPlaying: boolean }
  | { type: typeof PlaybackActionType.SetShuffle; shuffleState: boolean }
  | { type: typeof PlaybackActionType.SetTrack; currentTrack: CurrentTrack | null }
  | { type: typeof PlaybackActionType.SetError; error: string }
  | { type: typeof PlaybackActionType.ClearError };

/** The methods and state exposed by the PlaybackContext. */
interface PlaybackContextValue extends PlaybackState {
  syncPlaybackState: () => Promise<void>;
  play: () => Promise<void>;
  pause: () => Promise<void>;
  skipNext: () => Promise<void>;
  skipPrevious: () => Promise<void>;
  toggleShuffle: () => Promise<void>;
  restart: () => Promise<void>;
  clearError: () => void;
}

const initialState: PlaybackState = {
  currentTrack: null,
  isPlaying: false,
  shuffleState: false,
  isLoading: true,
  error: null,
};

function playbackReducer(
  state: PlaybackState,
  action: PlaybackAction,
): PlaybackState {
  switch (action.type) {
    case PlaybackActionType.SetLoading:
      return { ...state, isLoading: action.isLoading };
    case PlaybackActionType.SyncState:
      return {
        ...state,
        currentTrack: action.currentTrack,
        isPlaying: action.isPlaying,
        shuffleState: action.shuffleState,
        isLoading: false,
        error: null,
      };
    case PlaybackActionType.SetPlaying:
      return { ...state, isPlaying: action.isPlaying };
    case PlaybackActionType.SetShuffle:
      return { ...state, shuffleState: action.shuffleState };
    case PlaybackActionType.SetTrack:
      return { ...state, currentTrack: action.currentTrack };
    case PlaybackActionType.SetError:
      return { ...state, error: action.error, isLoading: false };
    case PlaybackActionType.ClearError:
      return { ...state, error: null };
    default:
      return state;
  }
}

const PlaybackContext = createContext<PlaybackContextValue | undefined>(
  undefined,
);

/** Props for the PlaybackProvider component. */
interface PlaybackProviderProps {
  children: ReactNode;
}

/**
 * Provides playback state and control actions to the component tree.
 * Must be rendered inside AuthProvider (playback requires authentication).
 */
export function PlaybackProvider({ children }: PlaybackProviderProps) {
  const [state, dispatch] = useReducer(playbackReducer, initialState);

  /**
   * Fetches both playback state and currently-playing track from the backend,
   * then syncs the reducer state.
   */
  const syncPlaybackState = useCallback(async () => {
    try {
      const [playbackState, currentTrack] = await Promise.all([
        spotifyService.getPlaybackState(),
        spotifyService.getCurrentlyPlaying(),
      ]);

      dispatch({
        type: PlaybackActionType.SyncState,
        currentTrack: currentTrack,
        isPlaying: playbackState?.isPlaying ?? false,
        shuffleState: playbackState?.shuffleState ?? false,
      });
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to sync playback state.",
      });
    }
  }, []);

  const play = useCallback(async () => {
    // Optimistic update
    dispatch({ type: PlaybackActionType.SetPlaying, isPlaying: true });
    try {
      await spotifyService.play();
      setTimeout(() => void syncPlaybackState(), 100);
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to resume playback.",
      });
      dispatch({ type: PlaybackActionType.SetPlaying, isPlaying: false });
    }
  }, [syncPlaybackState]);

  const pause = useCallback(async () => {
    dispatch({ type: PlaybackActionType.SetPlaying, isPlaying: false });
    try {
      await spotifyService.pause();
      setTimeout(() => void syncPlaybackState(), 100);
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to pause playback.",
      });
      dispatch({ type: PlaybackActionType.SetPlaying, isPlaying: true });
    }
  }, [syncPlaybackState]);

  const skipNext = useCallback(async () => {
    try {
      await spotifyService.skipNext();
      setTimeout(() => void syncPlaybackState(), 100);
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to skip to next track.",
      });
    }
  }, [syncPlaybackState]);

  const skipPrevious = useCallback(async () => {
    try {
      await spotifyService.skipPrevious();
      setTimeout(() => void syncPlaybackState(), 100);
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to skip to previous track.",
      });
    }
  }, [syncPlaybackState]);

  const toggleShuffle = useCallback(async () => {
    // Optimistic update
    dispatch({
      type: PlaybackActionType.SetShuffle,
      shuffleState: !state.shuffleState,
    });
    try {
      const result = await spotifyService.toggleShuffle();
      dispatch({
        type: PlaybackActionType.SetShuffle,
        shuffleState: result.newShuffleState,
      });
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to toggle shuffle.",
      });
      // Revert optimistic update
      dispatch({
        type: PlaybackActionType.SetShuffle,
        shuffleState: state.shuffleState,
      });
    }
  }, [state.shuffleState]);

  const restart = useCallback(async () => {
    try {
      await spotifyService.restart();
      setTimeout(() => void syncPlaybackState(), 100);
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to restart track.",
      });
    }
  }, [syncPlaybackState]);

  const clearError = useCallback(() => {
    dispatch({ type: PlaybackActionType.ClearError });
  }, []);

  const value: PlaybackContextValue = {
    ...state,
    syncPlaybackState,
    play,
    pause,
    skipNext,
    skipPrevious,
    toggleShuffle,
    restart,
    clearError,
  };

  return (
    <PlaybackContext.Provider value={value}>{children}</PlaybackContext.Provider>
  );
}

/**
 * Custom hook to access the playback context. Must be used within a PlaybackProvider.
 */
export function usePlayback(): PlaybackContextValue {
  const context = useContext(PlaybackContext);
  if (context === undefined) {
    throw new Error("usePlayback must be used within a PlaybackProvider");
  }
  return context;
}
