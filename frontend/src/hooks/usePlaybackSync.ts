import { useEffect } from "react";
import { usePlayback } from "./usePlayback";

/** Interval (ms) between syncs while playback is active. */
const ACTIVE_SYNC_INTERVAL = 3_000;

/** Interval (ms) between syncs while playback is idle. */
const IDLE_SYNC_INTERVAL = 9_000;

/**
 * Keeps the app in step with Spotify for as long as the calling screen is mounted:
 * one sync straight away, then a loop that never stops.
 *
 * The loop only changes cadence, faster while playing and slower while idle. Because
 * the Pi does not own playback, polling must never reach zero: that is the only way to
 * notice a track ending, a track starting from the PC, or a pause happening elsewhere.
 */
export function usePlaybackSync(): void {
  const { isPlaying, syncPlaybackState } = usePlayback();

  // Sync on arrival, so a screen never starts out showing what was true when it was
  // last open.
  useEffect(() => {
    void syncPlaybackState();
  }, [syncPlaybackState]);

  // Sync loop — unconditional. `isPlaying` selects the cadence, nothing more.
  useEffect(() => {
    const interval = isPlaying ? ACTIVE_SYNC_INTERVAL : IDLE_SYNC_INTERVAL;
    const id = setInterval(() => void syncPlaybackState(), interval);
    return () => clearInterval(id);
  }, [isPlaying, syncPlaybackState]);
}
