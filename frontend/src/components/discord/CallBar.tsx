import { ChevronUp } from "lucide-react";
import type { DiscordState } from "../../models/discord";
import { describeConnection } from "../../context/discordReducer";
import { DiscordAvatar } from "./DiscordAvatar";
import { SelfControls } from "./SelfControls";

/** Props for the CallBar component. */
export interface CallBarProps {
  /** The state; its call must be non-null. */
  state: DiscordState;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  /** Opens the call sheet. */
  onOpen: () => void;
  onMute: (mute: boolean) => Promise<void>;
  onDeafen: (deaf: boolean) => Promise<void>;
}

/**
 * The slim persistent bar shown while in a call, so a call is never invisible even
 * with the sheet dismissed. Tap it to open the sheet; mute and deafen are one tap away.
 */
export function CallBar({ state, isLive, onOpen, onMute, onDeafen }: CallBarProps) {
  const others = state.call?.participants.filter((p) => !p.isSelf) ?? [];
  const connecting = describeConnection(state.connectionState);
  const title = others.length > 0 ? others.map((p) => p.user.displayName).join(", ") : "Waiting for others…";

  return (
    <div className="flex items-center gap-2 rounded-full border border-gray-700 bg-black/75 p-1.5 pr-2 shadow-lg backdrop-blur-md">
      <button
        onClick={onOpen}
        className="flex min-w-0 items-center gap-3 rounded-full py-1 pl-1.5 pr-3 text-left transition-colors hover:bg-white/5 focus:outline-none focus:ring-2 focus:ring-green-500"
        aria-label="Open Discord call controls"
      >
        <div className="flex -space-x-3">
          {others.slice(0, 3).map((p) => (
            <DiscordAvatar key={p.user.id} user={p.user} isSpeaking={p.isSpeaking} sizeClassName="h-9 w-9 text-sm" />
          ))}
        </div>
        <div className="min-w-0">
          <p className="max-w-[12rem] truncate text-sm font-medium text-white sm:max-w-[18rem]">{title}</p>
          <p className="flex items-center gap-1.5 text-xs text-gray-400">
            <span
              className={`h-2 w-2 rounded-full ${connecting || !isLive ? "animate-pulse bg-amber-400" : "bg-spotify-green"}`}
              aria-hidden="true"
            />
            {connecting ?? (isLive ? "Discord call" : "Not live")}
          </p>
        </div>
        <ChevronUp className="h-4 w-4 shrink-0 text-gray-400" aria-hidden="true" />
      </button>

      <SelfControls
        selfMute={state.selfMute}
        selfDeaf={state.selfDeaf}
        isLive={isLive}
        onMute={onMute}
        onDeafen={onDeafen}
        sizeClassName="h-11 w-11"
      />
    </div>
  );
}
