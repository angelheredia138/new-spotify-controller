import { useEffect, useRef, useState } from "react";
import type { LucideIcon } from "lucide-react";

/** How long a press must last to confirm. */
export const HOLD_MS = 1_000;

/** Props for the HoldButton component. */
interface HoldButtonProps {
  icon: LucideIcon;
  label: string;
  /** The hint under the label, such as "Hold to shut down". */
  hint: string;
  /** Runs once the press has lasted {@link HOLD_MS}. */
  onConfirm: () => void;
  /** Red for the actions that turn things off. */
  tone?: "danger" | "calm";
  disabled?: boolean;
}

/**
 * A button that only acts when held: a fill sweeps across it while the finger stays
 * down, and lifting early cancels. Used for the actions a stray tap must never trigger.
 */
export function HoldButton({ icon: Icon, label, hint, onConfirm, tone = "danger", disabled }: HoldButtonProps) {
  const [holding, setHolding] = useState(false);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const cancel = () => {
    if (timer.current !== null) {
      clearTimeout(timer.current);
      timer.current = null;
    }
    setHolding(false);
  };

  const start = () => {
    if (disabled) {
      return;
    }

    cancel();
    setHolding(true);
    timer.current = setTimeout(() => {
      timer.current = null;
      setHolding(false);
      onConfirm();
    }, HOLD_MS);
  };

  useEffect(() => cancel, []);

  const fill = tone === "danger" ? "bg-red-500/40" : "bg-indigo-400/35";

  return (
    <button
      onPointerDown={start}
      onPointerUp={cancel}
      onPointerLeave={cancel}
      onPointerCancel={cancel}
      onContextMenu={(e) => e.preventDefault()}
      onKeyDown={(e) => {
        // Keyboard users confirm with Enter held, the same way.
        if ((e.key === "Enter" || e.key === " ") && !e.repeat) start();
      }}
      onKeyUp={cancel}
      disabled={disabled}
      className="relative flex h-16 w-full select-none items-center gap-3 overflow-hidden rounded-xl bg-white/[0.07] px-4 text-left ring-1 ring-white/10 focus:outline-none focus:ring-2 focus:ring-green-500 disabled:opacity-40"
      aria-label={`${label}: ${hint}`}
    >
      {/* The fill: sweeps across over HOLD_MS while held, snaps back when released. */}
      <span
        className={`absolute inset-y-0 left-0 ${fill} ${holding ? "w-full" : "w-0"}`}
        style={{ transition: holding ? `width ${HOLD_MS}ms linear` : "width 150ms ease-out" }}
        aria-hidden
      />
      <Icon className={`relative h-6 w-6 shrink-0 ${tone === "danger" ? "text-red-300" : "text-indigo-200"}`} aria-hidden />
      <span className="relative min-w-0">
        <span className="block truncate font-semibold text-white">{label}</span>
        <span className="block truncate text-xs text-gray-400">{hint}</span>
      </span>
    </button>
  );
}
