import type { LucideIcon } from "lucide-react";

/** Props for the HubTile component. */
interface HubTileProps {
  icon: LucideIcon;
  label: string;
  /** A second line: a state ("Headphones") or a hint ("Soon"). */
  detail?: string;
  /** What a tap does. Without it the tile is shown dimmed and does nothing. */
  onClick?: () => void;
}

/**
 * One square home-screen tile. A tile either opens a screen or acts on the spot; one
 * with nothing to do yet is dimmed, so the layout can be judged before every feature
 * exists.
 */
export function HubTile({ icon: Icon, label, detail, onClick }: HubTileProps) {
  return (
    <button
      onClick={onClick}
      disabled={!onClick}
      className="flex h-28 flex-col justify-between rounded-2xl bg-white/[0.07] p-4 text-left ring-1 ring-white/10 transition-transform active:scale-[0.97] focus:outline-none focus:ring-2 focus:ring-green-500 disabled:opacity-40 disabled:active:scale-100"
    >
      <Icon className="h-7 w-7 text-white" strokeWidth={1.75} aria-hidden />
      <div className="min-w-0">
        <p className="truncate font-semibold text-white">{label}</p>
        {detail && <p className="truncate text-xs text-gray-400">{detail}</p>}
      </div>
    </button>
  );
}
