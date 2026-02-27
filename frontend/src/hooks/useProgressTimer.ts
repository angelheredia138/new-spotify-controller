import { useEffect, useRef } from "react";
import { usePlayback } from "./usePlayback";

/** Interval (ms) for the local progress timer tick. */
const TICK_INTERVAL = 50;

/** Interval (ms) between full sync calls to Spotify backend. */
const SYNC_INTERVAL = 3_000;

/**
 * Manages the local 50ms progress timer and 3-second sync interval.
 *
 * - When `isPlaying` is true, starts a 50ms interval that calculates elapsed
 *   time via `performance.now()` and dispatches PROGRESS_TICK to the context.
 * - A separate 3s interval calls `syncPlaybackState()` to correct drift and
 *   detect song changes.
 * - When `isPlaying` becomes false, both intervals are stopped.
 * - When the track ends (progressMs >= durationMs), the local timer stops and
 *   a full sync is triggered to load the next track.
 * - All intervals are cleaned up on unmount.
 */
export function useProgressTimer(): void {
  const { isPlaying, progressMs, durationMs, syncPlaybackState, dispatch } =
    usePlayback();

  const tickRef = useRef<ReturnType<typeof setInterval> | null>(null);
  const syncRef = useRef<ReturnType<typeof setInterval> | null>(null);
  const lastTickTime = useRef<number>(0);

  // Keep mutable refs so the interval callbacks always see latest values
  // without needing to restart intervals on every state change.
  const isPlayingRef = useRef(isPlaying);
  const progressRef = useRef(progressMs);
  const durationRef = useRef(durationMs);

  isPlayingRef.current = isPlaying;
  progressRef.current = progressMs;
  durationRef.current = durationMs;

  /** Stops both the local tick timer and sync interval. */
  const stopTimers = () => {
    if (tickRef.current !== null) {
      clearInterval(tickRef.current);
      tickRef.current = null;
    }
    if (syncRef.current !== null) {
      clearInterval(syncRef.current);
      syncRef.current = null;
    }
  };

  /** Starts the local tick timer and sync interval. */
  const startTimers = () => {
    // Don't double-start
    stopTimers();

    lastTickTime.current = performance.now();

    // Local progress tick — 50ms, using performance.now() for accuracy
    tickRef.current = setInterval(() => {
      const now = performance.now();
      const deltaMs = now - lastTickTime.current;
      lastTickTime.current = now;

      // Check if track has ended
      if (
        progressRef.current >= durationRef.current &&
        durationRef.current > 0
      ) {
        stopTimers();
        // Trigger a full sync to load the next track
        void syncPlaybackState();
        return;
      }

      dispatch({ type: "PROGRESS_TICK" as const, deltaMs });
    }, TICK_INTERVAL);

    // Periodic sync — correct drift and detect song changes
    syncRef.current = setInterval(() => {
      if (isPlayingRef.current) {
        void syncPlaybackState();
      }
    }, SYNC_INTERVAL);
  };

  // Start/stop timers based on isPlaying
  useEffect(() => {
    if (isPlaying && durationMs > 0) {
      startTimers();
    } else {
      stopTimers();
    }

    return stopTimers;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [isPlaying, durationMs]);

  // Cleanup on unmount
  useEffect(() => {
    return stopTimers;
  }, []);
}
