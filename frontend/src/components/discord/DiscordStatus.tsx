import { AlertTriangle, Info, ShieldAlert } from "lucide-react";
import type { DiscordStatusLine } from "../../context/discordReducer";

/** Props for the DiscordStatus component. */
export interface DiscordStatusProps {
  /** Why Discord is not live. */
  status: DiscordStatusLine;
}

const TONES = {
  info: { icon: Info, className: "border-gray-600 text-gray-200" },
  warning: { icon: AlertTriangle, className: "border-amber-600/70 text-amber-200" },
  error: { icon: ShieldAlert, className: "border-red-700 text-red-200" },
} as const;

/**
 * A small pill explaining why Discord is not live. Each state has its own message,
 * because each has a different fix: start the agent, wake the PC, open Discord,
 * re-authorize. Shown only when something is wrong — idle and healthy shows nothing.
 */
export function DiscordStatus({ status }: DiscordStatusProps) {
  const tone = TONES[status.tone];
  const Icon = tone.icon;

  return (
    <div
      role="status"
      className={`flex items-center gap-2 rounded-full border bg-black/75 px-3 py-1.5 text-xs shadow-lg backdrop-blur-md sm:text-sm ${tone.className}`}
    >
      {status.isPending ? (
        <div className="h-3.5 w-3.5 animate-spin rounded-full border-2 border-gray-600 border-t-spotify-green" aria-hidden="true" />
      ) : (
        <Icon className="h-4 w-4 shrink-0" aria-hidden="true" />
      )}
      <span>{status.message}</span>
    </div>
  );
}
