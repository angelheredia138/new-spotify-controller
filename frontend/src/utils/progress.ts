/** The timestamp anchor a playback position is derived from. */
export interface ProgressAnchor {
  /** Playback position (ms) as of `anchorAt`. */
  anchorProgressMs: number;
  /** `performance.now()` timestamp at which `anchorProgressMs` was captured. */
  anchorAt: number;
  /** Total track duration in ms. */
  durationMs: number;
  /** Whether the position should advance with the clock. */
  isPlaying: boolean;
}

/**
 * Derives the playback position to display from a timestamp anchor.
 *
 * Because the value is computed rather than accumulated, a throttled tab or a
 * blanked display self-corrects on the very next repaint instead of drifting —
 * and can never be pushed past the end of the track by one oversized delta.
 *
 * @param anchor — the anchor the position is measured from.
 * @param now — the `performance.now()` value to measure to.
 * @returns the position in ms, clamped to `[0, durationMs]`.
 */
export function deriveProgressMs(anchor: ProgressAnchor, now: number): number {
  const elapsed = anchor.isPlaying ? now - anchor.anchorAt : 0;
  const raw = anchor.anchorProgressMs + elapsed;
  const upper = anchor.durationMs > 0 ? anchor.durationMs : 0;
  return Math.min(Math.max(raw, 0), upper);
}
