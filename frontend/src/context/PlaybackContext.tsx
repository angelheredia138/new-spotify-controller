import {
  createContext,
  useContext,
  useReducer,
  useCallback,
  type ReactNode,
} from "react";
import type { CurrentTrack, PlaylistSummary } from "../models/playback";
import * as spotifyService from "../services/spotifyService";

/** The shape of the playback state managed by the context. */
interface PlaybackState {
  currentTrack: CurrentTrack | null;
  isPlaying: boolean;
  shuffleState: boolean;
  progressMs: number;
  durationMs: number;
  volumePercent: number;
  isLoading: boolean;
  error: string | null;
  playlists: PlaylistSummary[];
  selectedPlaylistId: string | null;
  playlistImageUrl: string | null;
}

/** Discriminated union action type tags for the playback reducer. */
const PlaybackActionType = {
  SetLoading: "SET_LOADING",
  SyncState: "SYNC_STATE",
  SetPlaying: "SET_PLAYING",
  SetShuffle: "SET_SHUFFLE",
  SetTrack: "SET_TRACK",
  SetProgress: "SET_PROGRESS",
  ProgressTick: "PROGRESS_TICK",
  SetVolume: "SET_VOLUME",
  SetError: "SET_ERROR",
  ClearError: "CLEAR_ERROR",
  SetPlaylists: "SET_PLAYLISTS",
  SetSelectedPlaylist: "SET_SELECTED_PLAYLIST",
  SetPlaylistImage: "SET_PLAYLIST_IMAGE",
} as const;

/** Actions that can be dispatched to update playback state. */
type PlaybackAction =
  | { type: typeof PlaybackActionType.SetLoading; isLoading: boolean }
  | {
      type: typeof PlaybackActionType.SyncState;
      currentTrack: CurrentTrack | null;
      isPlaying: boolean;
      shuffleState: boolean;
      progressMs: number;
      durationMs: number;
      volumePercent: number;
    }
  | { type: typeof PlaybackActionType.SetPlaying; isPlaying: boolean }
  | { type: typeof PlaybackActionType.SetShuffle; shuffleState: boolean }
  | {
      type: typeof PlaybackActionType.SetTrack;
      currentTrack: CurrentTrack | null;
    }
  | { type: typeof PlaybackActionType.SetProgress; progressMs: number }
  | { type: typeof PlaybackActionType.ProgressTick; deltaMs: number }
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

/** The methods and state exposed by the PlaybackContext. */
interface PlaybackContextValue extends PlaybackState {
  syncPlaybackState: () => Promise<void>;
  fetchPlaylists: () => Promise<void>;
  changePlaylist: (playlistId: string) => Promise<void>;
  play: () => Promise<void>;
  pause: () => Promise<void>;
  skipNext: () => Promise<void>;
  skipPrevious: () => Promise<void>;
  toggleShuffle: () => Promise<void>;
  restart: () => Promise<void>;
  seekTo: (positionMs: number) => Promise<void>;
  dispatch: React.Dispatch<PlaybackAction>;
  clearError: () => void;
}

const initialState: PlaybackState = {
  currentTrack: null,
  isPlaying: false,
  shuffleState: false,
  progressMs: 0,
  durationMs: 0,
  volumePercent: 50,
  isLoading: true,
  error: null,
  playlists: [],
  selectedPlaylistId: null,
  playlistImageUrl: null,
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
        progressMs: action.progressMs,
        durationMs: action.durationMs,
        volumePercent: action.volumePercent,
        isLoading: false,
        error: null,
      };
    case PlaybackActionType.SetPlaying:
      return { ...state, isPlaying: action.isPlaying };
    case PlaybackActionType.SetShuffle:
      return { ...state, shuffleState: action.shuffleState };
    case PlaybackActionType.SetTrack:
      return { ...state, currentTrack: action.currentTrack };
    case PlaybackActionType.SetProgress:
      return { ...state, progressMs: action.progressMs };
    case PlaybackActionType.ProgressTick: {
      const newProgress = Math.min(
        state.progressMs + action.deltaMs,
        state.durationMs,
      );
      return { ...state, progressMs: newProgress };
    }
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
        progressMs: playbackState?.progressMs ?? currentTrack?.progressMs ?? 0,
        durationMs: playbackState?.durationMs ?? currentTrack?.durationMs ?? 0,
        volumePercent: playbackState?.device?.volumePercent ?? 50,
      });

      // Detect active playlist from context URI
      const contextUri = playbackState?.contextUri;
      if (contextUri && contextUri.startsWith("spotify:playlist:")) {
        const playlistId = contextUri.split(":")[2];
        dispatch({
          type: PlaybackActionType.SetSelectedPlaylist,
          selectedPlaylistId: playlistId,
        });

        // Fetch playlist image for the active playlist
        try {
          const imageUrl = await spotifyService.getPlaylistImage(playlistId);
          dispatch({
            type: PlaybackActionType.SetPlaylistImage,
            playlistImageUrl: imageUrl,
          });
        } catch {
          // Non-critical — don't set an error for image fetch failure
          console.warn("Failed to fetch playlist image");
        }
      }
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
      dispatch({ type: PlaybackActionType.SetProgress, progressMs: 0 });
      setTimeout(() => void syncPlaybackState(), 100);
    } catch {
      dispatch({
        type: PlaybackActionType.SetError,
        error: "Failed to restart track.",
      });
    }
  }, [syncPlaybackState]);

  const seekTo = useCallback(
    async (positionMs: number) => {
      // Optimistic update
      dispatch({
        type: PlaybackActionType.SetProgress,
        progressMs: positionMs,
      });
      try {
        await spotifyService.seek(positionMs);
      } catch {
        dispatch({
          type: PlaybackActionType.SetError,
          error: "Failed to seek.",
        });
        // Sync to get the real position back
        void syncPlaybackState();
      }
    },
    [syncPlaybackState],
  );

  const clearError = useCallback(() => {
    dispatch({ type: PlaybackActionType.ClearError });
  }, []);

  /**
   * Fetches the user's playlists from the backend.
   * Also adds an "Unknown Playlist" entry if the currently active playlist
   * is not found in the user's list.
   */
  const fetchPlaylists = useCallback(async () => {
    try {
      const playlists = await spotifyService.getPlaylists();
      dispatch({ type: PlaybackActionType.SetPlaylists, playlists });
    } catch {
      console.warn("Failed to fetch playlists");
      dispatch({ type: PlaybackActionType.SetPlaylists, playlists: [] });
    }
  }, []);

  /**
   * Switches playback to a different playlist, then fast-polls for state sync.
   * Polling intervals: 100ms, 300ms, 600ms, 1000ms (Spotify needs time to update).
   */
  const changePlaylist = useCallback(
    async (playlistId: string) => {
      try {
        await spotifyService.changePlaylist(playlistId);
        dispatch({
          type: PlaybackActionType.SetSelectedPlaylist,
          selectedPlaylistId: playlistId,
        });

        // Pre-fetch the new playlist image immediately
        try {
          const imageUrl = await spotifyService.getPlaylistImage(playlistId);
          dispatch({
            type: PlaybackActionType.SetPlaylistImage,
            playlistImageUrl: imageUrl,
          });
        } catch {
          console.warn("Failed to fetch playlist image after switch");
        }

        // Fast-poll for state change
        const timeouts = [100, 300, 600, 1000];
        for (const timeout of timeouts) {
          await new Promise((r) => setTimeout(r, timeout));
          await syncPlaybackState();
        }
      } catch {
        dispatch({
          type: PlaybackActionType.SetError,
          error: "Failed to change playlist.",
        });
      }
    },
    [syncPlaybackState],
  );

  const value: PlaybackContextValue = {
    ...state,
    syncPlaybackState,
    fetchPlaylists,
    changePlaylist,
    play,
    pause,
    skipNext,
    skipPrevious,
    toggleShuffle,
    restart,
    seekTo,
    dispatch,
    clearError,
  };

  return (
    <PlaybackContext.Provider value={value}>
      {children}
    </PlaybackContext.Provider>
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
