import { useState } from "react";
import type { DiscordOngoingCall } from "../../models/discord";
import { ongoingCallSummary, ongoingCallTitle } from "../../utils/discordCall";
import { DiscordAvatar } from "./DiscordAvatar";

/** Props for the OngoingCallChip component. */
export interface OngoingCallChipProps {
  /** The call going on without the user. */
  call: DiscordOngoingCall;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  /** Joins it. */
  onJoin: (channelId: string) => Promise<void>;
}

/**
 * A call the user left, missed or ignored that others are still in. Discord tells
 * third-party apps nothing when someone rings the user back into such a call, so this
 * stays up until the call ends, and Join is the way back in.
 */
export function OngoingCallChip({ call, isLive, onJoin }: OngoingCallChipProps) {
  const [pending, setPending] = useState(false);
  const title = ongoingCallTitle(call);

  const join = async () => {
    setPending(true);
    try {
      await onJoin(call.channelId);
    } finally {
      setPending(false);
    }
  };

  return (
    <div className="flex w-72 items-center gap-2 rounded-xl border border-gray-700 bg-black/70 p-1.5 pl-2 shadow-lg backdrop-blur-md">
      <div className="flex shrink-0 -space-x-2">
        {call.participants.slice(0, 3).map((u) => (
          <DiscordAvatar key={u.id} user={u} sizeClassName="h-7 w-7 text-xs" />
        ))}
      </div>
      <div className="min-w-0 flex-1">
        <p className="truncate text-sm font-medium text-white">{title}</p>
        <p className="truncate text-xs text-gray-400">Call in progress · {ongoingCallSummary(call)}</p>
      </div>
      <button
        onClick={() => void join()}
        disabled={!isLive || pending}
        className="h-10 shrink-0 rounded-full bg-spotify-green px-4 text-sm font-semibold text-black transition-colors hover:bg-spotify-green-hover disabled:opacity-50 focus:outline-none focus:ring-2 focus:ring-green-300"
        aria-label={`Join the call in ${title}`}
      >
        {pending ? "Joining…" : "Join"}
      </button>
    </div>
  );
}
