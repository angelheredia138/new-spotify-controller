import { useRef } from "react";
import { MoreHorizontal, type LucideIcon } from "lucide-react";

/** How long a press must last to count as a long press. */
const LONG_PRESS_MS = 500;

/** Props for the HubTile component. */
interface HubTileProps {
  icon: LucideIcon;
  label: string;
  /** A second line: a state ("Headphones") or a hint ("Soon"). */
  detail?: string;
  /** What a tap does. Without it the tile is shown dimmed and does nothing. */
  onClick?: () => void;
  /**
   * A second action, for a tile whose tap acts on the spot: a "⋯" in the corner, and a
   * long press anywhere on the tile, both do it. Typically "open the full view".
   */
  onMore?: () => void;
  /** What the "⋯" button is called for screen readers, such as "Audio settings". */
  moreLabel?: string;
  /** Highlights the tile, for a tile showing an "on" state. */
  isActive?: boolean;
}

/**
 * One slim home-screen tile: icon on the left, label and state beside it. A tile
 * either opens a screen or acts on the spot; one
 * with nothing to do yet is dimmed, so the layout can be judged before every feature
 * exists.
 */
export function HubTile({ icon: Icon, label, detail, onClick, onMore, moreLabel, isActive }: HubTileProps) {
  const pressTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const longPressed = useRef(false);

  const cancelPress = () => {
    if (pressTimer.current !== null) {
      clearTimeout(pressTimer.current);
      pressTimer.current = null;
    }
  };

  const startPress = () => {
    longPressed.current = false;
    if (!onMore) {
      return;
    }

    cancelPress();
    pressTimer.current = setTimeout(() => {
      longPressed.current = true;
      onMore();
    }, LONG_PRESS_MS);
  };

  const handleClick = () => {
    // The long press already did its thing; the click that follows release must not.
    if (longPressed.current) {
      longPressed.current = false;
      return;
    }
    onClick?.();
  };

  return (
    <div className="relative">
      <button
        onClick={handleClick}
        onPointerDown={startPress}
        onPointerUp={cancelPress}
        onPointerLeave={cancelPress}
        onPointerCancel={cancelPress}
        onContextMenu={(e) => onMore && e.preventDefault()}
        disabled={!onClick}
        className={`flex h-18 w-full items-center gap-3 rounded-2xl px-3.5 text-left ring-1 transition-transform select-none active:scale-[0.97] focus:outline-none focus:ring-2 focus:ring-accent disabled:opacity-40 disabled:active:scale-100 ${
          isActive ? "bg-accent/15 ring-accent/40" : "bg-white/[0.07] ring-white/10"
        }`}
      >
        <Icon className={`h-6 w-6 shrink-0 ${isActive ? "text-accent-light" : "text-white"}`} strokeWidth={1.75} aria-hidden />
        <div className="min-w-0">
          <p className="truncate text-[15px] font-semibold leading-5 text-white">{label}</p>
          {detail && <p className="truncate text-xs text-gray-400">{detail}</p>}
        </div>
      </button>

      {onMore && (
        // A finger-sized target in the corner, above the label's line; the icon stays small.
        <button
          onClick={onMore}
          className="absolute right-0 top-0 flex h-10 w-10 items-start justify-end rounded-tr-2xl p-1.5 text-gray-400 transition-colors hover:text-white focus:outline-none focus:ring-2 focus:ring-accent"
          aria-label={moreLabel ?? `${label} settings`}
        >
          <MoreHorizontal className="h-4 w-4" aria-hidden />
        </button>
      )}
    </div>
  );
}
