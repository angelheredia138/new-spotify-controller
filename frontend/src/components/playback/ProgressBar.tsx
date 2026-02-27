import { useRef, useCallback, type MouseEvent } from "react";
import { formatTime } from "../../utils/formatTime";

/** Props for the ProgressBar component. */
interface ProgressBarProps {
  /** Current playback position in milliseconds. */
  progressMs: number;
  /** Total track duration in milliseconds. */
  durationMs: number;
  /** Called when the user clicks/drags to seek to a position. */
  onSeek: (positionMs: number) => void;
}

/**
 * Displays a clickable progress bar with current/total time labels.
 *
 * - Green-500 fill on a gray-600 track, rounded.
 * - Clicking anywhere on the bar seeks to that proportional position.
 * - Time labels in "m:ss" format on each side.
 */
export function ProgressBar({
  progressMs,
  durationMs,
  onSeek,
}: ProgressBarProps) {
  const trackRef = useRef<HTMLDivElement>(null);

  const percentage = durationMs > 0 ? (progressMs / durationMs) * 100 : 0;

  /** Calculates the seek position from a mouse/click event on the track. */
  const handleSeek = useCallback(
    (e: MouseEvent<HTMLDivElement>) => {
      const track = trackRef.current;
      if (!track || durationMs <= 0) return;

      const rect = track.getBoundingClientRect();
      const clickX = e.clientX - rect.left;
      const fraction = Math.max(0, Math.min(1, clickX / rect.width));
      const positionMs = fraction * durationMs;

      onSeek(positionMs);
    },
    [durationMs, onSeek],
  );

  return (
    <div className="flex w-full items-center gap-3">
      {/* Current time */}
      <span className="min-w-[3ch] text-right text-xs tabular-nums text-gray-400">
        {formatTime(progressMs)}
      </span>

      {/* Progress track (clickable) */}
      <div
        ref={trackRef}
        className="relative h-1.5 flex-1 cursor-pointer rounded-full bg-gray-600 transition-all hover:h-2 focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        onClick={handleSeek}
        role="slider"
        aria-label="Seek"
        aria-valuemin={0}
        aria-valuemax={durationMs}
        aria-valuenow={progressMs}
        tabIndex={0}
      >
        {/* Filled portion */}
        <div
          className="absolute inset-y-0 left-0 rounded-full bg-green-500"
          style={{ width: `${Math.min(percentage, 100)}%` }}
        />
      </div>

      {/* Total duration */}
      <span className="min-w-[3ch] text-xs tabular-nums text-gray-400">
        {formatTime(durationMs)}
      </span>
    </div>
  );
}
