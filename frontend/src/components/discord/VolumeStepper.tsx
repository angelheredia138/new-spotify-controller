import { useEffect, useRef, useState } from "react";
import { Minus, Plus } from "lucide-react";
import { DISCORD_MAX_VOLUME } from "../../models/discord";

/** Change per tap. */
const STEP = 10;

/** Wait after the last tap before sending, so a burst of taps sends one command. */
const DEBOUNCE_MS = 150;

/** Props for the VolumeStepper component. */
export interface VolumeStepperProps {
  /** The volume the server last reported, 0–200. */
  value: number;
  /** Sends a new volume. */
  onCommit: (volume: number) => Promise<void>;
  /** Disables both buttons. */
  disabled?: boolean;
  /** Whose volume, for screen readers. */
  label: string;
}

/**
 * Per-person volume as large −/+ targets over a filled bar, 0–200 in steps of 10.
 * Steppers rather than a slider: reliable with a fingertip, and no drag state to
 * reconcile with server state (audit P1-9).
 *
 * Taps show immediately; the command goes once tapping pauses. The optimistic value
 * stands only until that command settles — then the server's value, which by then
 * reflects the change, takes over again.
 */
export function VolumeStepper({ value, onCommit, disabled = false, label }: VolumeStepperProps) {
  const [pending, setPending] = useState<number | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const generation = useRef(0);

  useEffect(
    () => () => {
      if (timer.current) clearTimeout(timer.current);
    },
    [],
  );

  const shown = pending ?? Math.round(value);

  const step = (delta: number) => {
    const next = Math.min(DISCORD_MAX_VOLUME, Math.max(0, shown + delta));
    setPending(next);

    if (timer.current) clearTimeout(timer.current);
    timer.current = setTimeout(async () => {
      const mine = ++generation.current;
      await onCommit(next);
      // A later burst of taps owns the display now; only the latest may clear it.
      if (generation.current === mine) {
        setPending(null);
      }
    }, DEBOUNCE_MS);
  };

  const fill = (shown / DISCORD_MAX_VOLUME) * 100;

  return (
    <div className="flex items-center gap-2">
      <button
        onClick={() => step(-STEP)}
        disabled={disabled || shown <= 0}
        className="flex h-12 w-12 shrink-0 items-center justify-center rounded-full bg-gray-800 text-white transition-colors hover:bg-gray-700 active:bg-gray-600 disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-green-500"
        aria-label={`Turn ${label} down`}
      >
        <Minus className="h-5 w-5" />
      </button>

      <div className="flex w-24 flex-col items-center gap-1 sm:w-32">
        <div
          className="relative h-2 w-full overflow-hidden rounded-full bg-gray-700"
          role="meter"
          aria-label={`${label} volume`}
          aria-valuemin={0}
          aria-valuemax={DISCORD_MAX_VOLUME}
          aria-valuenow={shown}
        >
          <div className="absolute inset-y-0 left-0 rounded-full bg-spotify-green transition-[width] duration-150" style={{ width: `${fill}%` }} />
          {/* 100% — Discord's normal volume */}
          <div className="absolute inset-y-0 left-1/2 w-0.5 bg-white/50" aria-hidden="true" />
        </div>
        <span className="text-xs tabular-nums text-gray-300">{shown}%</span>
      </div>

      <button
        onClick={() => step(STEP)}
        disabled={disabled || shown >= DISCORD_MAX_VOLUME}
        className="flex h-12 w-12 shrink-0 items-center justify-center rounded-full bg-gray-800 text-white transition-colors hover:bg-gray-700 active:bg-gray-600 disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-green-500"
        aria-label={`Turn ${label} up`}
      >
        <Plus className="h-5 w-5" />
      </button>
    </div>
  );
}
