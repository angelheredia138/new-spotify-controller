import { useEffect, useState } from "react";
import { usePlayback } from "./usePlayback";
import { usePlaybackSync } from "./usePlaybackSync";
import { deriveProgressMs } from "../utils/progress";

/** Interval (ms) at which the progress display is repainted while playing. */
const TICK_INTERVAL = 50;

/**
 * Keeps the app in step with Spotify and returns the playback position to display.
 *
 * Two independent loops, deliberately given different lifetimes:
 *
 * - **The sync loop** ({@link usePlaybackSync}) runs for the entire lifetime of the
 *   page and is never stopped by playback state.
 * - **The repaint tick** is cosmetic. It stops when nothing is playing and never
 *   touches the sync loop.
 *
 * The returned position is derived from the reducer's timestamp anchor rather
 * than accumulated, so a throttled tab or a blanked display self-corrects on the
 * next repaint instead of drifting past the end of the track.
 *
 * @returns the current playback position in ms, clamped to `[0, durationMs]`.
 */
export function useProgressTimer(): number {
  const { isPlaying, anchorProgressMs, anchorAt, durationMs } = usePlayback();

  usePlaybackSync();

  // The clock reading the position is measured to, refreshed by the tick below.
  const [tickAt, setTickAt] = useState(0);

  // Repaint tick — cosmetic only, so it may stop while nothing is playing.
  useEffect(() => {
    if (!isPlaying || durationMs <= 0) return;
    const id = setInterval(() => setTickAt(performance.now()), TICK_INTERVAL);
    return () => clearInterval(id);
  }, [isPlaying, durationMs]);

  // `tickAt` lags a freshly written anchor by up to one tick, and is 0 before
  // the first tick — clamping to the anchor keeps the position from stepping
  // backwards in either case.
  const now = Math.max(tickAt, anchorAt);

  return deriveProgressMs(
    { anchorProgressMs, anchorAt, durationMs, isPlaying },
    now,
  );
}
