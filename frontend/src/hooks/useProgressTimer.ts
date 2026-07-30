import { useEffect, useState } from "react";
import { usePlayback } from "./usePlayback";
import { deriveProgressMs } from "../utils/progress";

/** Interval (ms) at which the progress display is repainted while playing. */
const TICK_INTERVAL = 50;

/** Interval (ms) between syncs while playback is active. */
const ACTIVE_SYNC_INTERVAL = 3_000;

/** Interval (ms) between syncs while playback is idle. */
const IDLE_SYNC_INTERVAL = 9_000;

/**
 * Keeps the app in step with Spotify and returns the playback position to display.
 *
 * Two independent loops, deliberately given different lifetimes:
 *
 * - **The sync loop** runs for the entire lifetime of the page and is never
 *   stopped by playback state. It only changes cadence — faster while playing,
 *   slower while idle. Because the Pi does not own playback, polling must never
 *   reach zero: that is the only way to notice a track ending, a track starting
 *   from the PC, or a pause happening elsewhere.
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
  const { isPlaying, anchorProgressMs, anchorAt, durationMs, syncPlaybackState } =
    usePlayback();

  // The clock reading the position is measured to, refreshed by the tick below.
  const [tickAt, setTickAt] = useState(0);

  // Sync loop — unconditional. `isPlaying` selects the cadence, nothing more.
  useEffect(() => {
    const interval = isPlaying ? ACTIVE_SYNC_INTERVAL : IDLE_SYNC_INTERVAL;
    const id = setInterval(() => void syncPlaybackState(), interval);
    return () => clearInterval(id);
  }, [isPlaying, syncPlaybackState]);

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
