import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useReducer,
  useState,
  type ReactNode,
} from "react";
import * as discordService from "../services/discordService";
import { ApiError } from "../services/apiError";
import { DiscordErrorCode } from "../models/discord";
import { useAuth } from "../hooks/useAuth";
import {
  DiscordActionType,
  discordReducer,
  initialDiscordState,
  selectDiscordView,
  type DiscordView,
} from "./discordReducer";

/**
 * Turns a command failure into something worth showing, or null for failures the next
 * state push already explains.
 */
function describeCommandError(error: unknown): string | null {
  if (error instanceof ApiError) {
    // The participant left between render and tap; the next push removes them.
    if (error.code === DiscordErrorCode.UserNotInCall) {
      return null;
    }

    return error.message;
  }

  return "Couldn't reach the Pi.";
}

/** The methods and state exposed by the DiscordContext. */
interface DiscordContextValue extends DiscordView {
  /** A command failure worth showing, or null. */
  error: string | null;
  clearError: () => void;
  answer: (channelId: string) => Promise<void>;
  dismissIncoming: (channelId: string) => Promise<void>;
  leave: () => Promise<void>;
  setSelfMute: (mute: boolean) => Promise<void>;
  setSelfDeafen: (deaf: boolean) => Promise<void>;
  setUserVolume: (userId: string, volume: number) => Promise<void>;
  setUserMute: (userId: string, mute: boolean) => Promise<void>;
  /** Whether the call sheet is open (only ever for the current call). */
  isCallSheetOpen: boolean;
  /** Opens the call sheet for the current call; does nothing outside a call. */
  openCallSheet: () => void;
  closeCallSheet: () => void;
}

const DiscordContext = createContext<DiscordContextValue | null>(null);

/**
 * Provides Discord call state from the backend's event stream, and the commands that
 * act on it.
 *
 * The stream is the only source of state. It is opened while logged in — it needs the
 * session cookie — and kept open by {@link discordService.connectEvents}, which
 * reconnects unconditionally.
 */
export function DiscordProvider({ children }: { children: ReactNode }) {
  const { isAuthenticated } = useAuth();
  const [state, dispatch] = useReducer(discordReducer, initialDiscordState);

  useEffect(() => {
    if (!isAuthenticated) {
      return;
    }

    const disconnect = discordService.connectEvents({
      onState: (server) => dispatch({ type: DiscordActionType.StateReceived, state: server }),
      onConnectionChange: (isOpen) => dispatch({ type: DiscordActionType.SocketChanged, isOpen }),
    });

    return () => {
      disconnect();
      dispatch({ type: DiscordActionType.Reset });
    };
  }, [isAuthenticated]);

  /** Runs a command, reporting a failure rather than throwing it at the component. */
  const run = useCallback(async (command: () => Promise<void>) => {
    try {
      await command();
    } catch (error) {
      const message = describeCommandError(error);
      if (message) {
        dispatch({ type: DiscordActionType.SetError, error: message });
      }
    }
  }, []);

  const clearError = useCallback(() => dispatch({ type: DiscordActionType.ClearError }), []);
  const answer = useCallback((channelId: string) => run(() => discordService.answer(channelId)), [run]);
  const dismissIncoming = useCallback(
    (channelId: string) => run(() => discordService.dismissIncoming(channelId)),
    [run],
  );
  const leave = useCallback(() => run(() => discordService.leave()), [run]);
  const setSelfMute = useCallback((mute: boolean) => run(() => discordService.setSelfMute(mute)), [run]);
  const setSelfDeafen = useCallback((deaf: boolean) => run(() => discordService.setSelfDeafen(deaf)), [run]);
  const setUserVolume = useCallback(
    (userId: string, volume: number) => run(() => discordService.setUserVolume(userId, volume)),
    [run],
  );
  const setUserMute = useCallback(
    (userId: string, mute: boolean) => run(() => discordService.setUserMute(userId, mute)),
    [run],
  );

  // The sheet belongs to one call. It is forgotten whenever the call changes, including
  // leaving, so answering or rejoining never brings it back up by itself (it did when
  // rejoining the channel it was last open for). Reset while rendering, not in an effect.
  const callId = state.server?.agent.link === "disabled" ? null : (state.server?.call?.channelId ?? null);
  const [sheetChannelId, setSheetChannelId] = useState<string | null>(null);
  const [seenCallId, setSeenCallId] = useState<string | null>(callId);
  if (callId !== seenCallId) {
    setSeenCallId(callId);
    setSheetChannelId(null);
  }
  const isCallSheetOpen = callId !== null && sheetChannelId === callId;
  const openCallSheet = useCallback(() => setSheetChannelId(callId), [callId]);
  const closeCallSheet = useCallback(() => setSheetChannelId(null), []);

  const value = useMemo<DiscordContextValue>(
    () => ({
      ...selectDiscordView(state),
      error: state.error,
      clearError,
      answer,
      dismissIncoming,
      leave,
      setSelfMute,
      setSelfDeafen,
      setUserVolume,
      setUserMute,
      isCallSheetOpen,
      openCallSheet,
      closeCallSheet,
    }),
    [
      state,
      clearError,
      answer,
      dismissIncoming,
      leave,
      setSelfMute,
      setSelfDeafen,
      setUserVolume,
      setUserMute,
      isCallSheetOpen,
      openCallSheet,
      closeCallSheet,
    ],
  );

  return <DiscordContext.Provider value={value}>{children}</DiscordContext.Provider>;
}

/**
 * Accesses Discord call state and commands. Must be used within a DiscordProvider.
 */
// eslint-disable-next-line react-refresh/only-export-components
export function useDiscord(): DiscordContextValue {
  const context = useContext(DiscordContext);
  if (!context) {
    throw new Error("useDiscord must be used within a DiscordProvider");
  }
  return context;
}
