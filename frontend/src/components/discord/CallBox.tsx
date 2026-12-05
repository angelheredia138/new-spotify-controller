import { HeadphoneOff, MicOff, VolumeX } from "lucide-react";
import type { DiscordParticipant, DiscordState } from "../../models/discord";
import { callHealth, callTitle, visibleRows, type CallHealth } from "../../utils/discordCall";
import { DiscordAvatar } from "./DiscordAvatar";

/** Props for the CallBox component. */
export interface CallBoxProps {
  /** The state; its call must be non-null. */
  state: DiscordState;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  /** Opens the call sheet. */
  onOpen: () => void;
}

const HEALTH_DOT: Record<CallHealth, string> = {
  good: "bg-spotify-green",
  connecting: "animate-pulse bg-amber-400",
  stale: "animate-pulse bg-amber-400",
  bad: "bg-red-500",
};

/**
 * The slim in-call box in the top-left corner, a vertical pill: a dot for how the call
 * is doing, then everyone in the call stacked below it as avatars with speaking rings and their mute state. No name and
 * no buttons; mute, deafen and leave live on the home screen's Discord tile and in the
 * call sheet, which a tap here opens.
 */
export function CallBox({ state, isLive, onOpen }: CallBoxProps) {
  const call = state.call;
  if (!call) {
    return null;
  }

  const { health, label } = callHealth(state.connectionState, isLive);
  const { rows, hidden } = visibleRows(call.participants);

  return (
    <button
      onClick={onOpen}
      className="flex flex-col items-center gap-2 rounded-full border border-gray-700 bg-black/70 px-1.5 pb-1.5 pt-3 shadow-lg backdrop-blur-md transition-colors hover:bg-black/80 focus:outline-none focus:ring-2 focus:ring-accent"
      aria-label={`Discord call with ${callTitle(call)}, ${label}. Open call controls`}
    >
      <span className={`h-2.5 w-2.5 shrink-0 rounded-full ${HEALTH_DOT[health]}`} title={label} aria-hidden="true" />
      <ul className="flex flex-col items-center gap-2">
        {rows.map((p) => (
          <CallBoxAvatar key={p.user.id} participant={p} />
        ))}
      </ul>
      {hidden > 0 && <span className="pb-1 text-xs font-semibold text-gray-300">+{hidden}</span>}
    </button>
  );
}

/**
 * One person: their avatar with the speaking ring, and a small badge for their mute
 * state. Deafened implies muted in Discord, so it replaces the mic badge; someone muted
 * for you is dimmed.
 */
function CallBoxAvatar({ participant }: { participant: DiscordParticipant }) {
  const { user, isMuted, isSelfMuted, isSelfDeafened, isSpeaking } = participant;
  const Badge = isSelfDeafened ? HeadphoneOff : isSelfMuted ? MicOff : isMuted ? VolumeX : null;
  const badgeLabel = isSelfDeafened ? "deafened" : isSelfMuted ? "muted" : isMuted ? "muted for you" : null;

  return (
    <li className="relative" title={user.displayName}>
      <div className={isMuted ? "opacity-50" : undefined}>
        <DiscordAvatar user={user} isSpeaking={isSpeaking} sizeClassName="h-8 w-8 text-xs" />
      </div>
      {Badge && (
        <span
          className="absolute -bottom-1 -right-1 flex h-4 w-4 items-center justify-center rounded-full bg-black ring-1 ring-black"
          aria-label={`${user.displayName} ${badgeLabel}`}
        >
          <Badge className={`h-3 w-3 ${isMuted && !isSelfMuted && !isSelfDeafened ? "text-amber-400" : "text-red-400"}`} />
        </span>
      )}
    </li>
  );
}
