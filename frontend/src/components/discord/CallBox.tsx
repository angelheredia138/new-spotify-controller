import { HeadphoneOff, MicOff, PhoneOff, VolumeX } from "lucide-react";
import type { DiscordParticipant, DiscordState } from "../../models/discord";
import { describeConnection } from "../../context/discordReducer";
import { callTitle, visibleRows } from "../../utils/discordCall";
import { DiscordAvatar } from "./DiscordAvatar";
import { SelfControls } from "./SelfControls";

/** Props for the CallBox component. */
export interface CallBoxProps {
  /** The state; its call must be non-null. */
  state: DiscordState;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  /** Opens the call sheet. */
  onOpen: () => void;
  onMute: (mute: boolean) => Promise<void>;
  onDeafen: (deaf: boolean) => Promise<void>;
  /** Leaves the call. */
  onLeave: () => Promise<void>;
}

/**
 * The in-call box in the top-left corner, styled after Discord's in-game overlay: the
 * call's name, the user's own mute, deafen and leave, and one row per person with their
 * speaking ring and mute state. Tap the name or the people to open the call sheet.
 */
export function CallBox({ state, isLive, onOpen, onMute, onDeafen, onLeave }: CallBoxProps) {
  const call = state.call;
  if (!call) {
    return null;
  }

  const connecting = describeConnection(state.connectionState);
  const { rows, hidden } = visibleRows(call.participants);
  const openLabel = `Open Discord call controls for ${callTitle(call)}`;

  return (
    <div className="w-60 rounded-xl border border-gray-700 bg-black/70 shadow-lg backdrop-blur-md">
      <div className="flex items-center gap-1.5 p-1.5">
        <button
          onClick={onOpen}
          className="min-w-0 flex-1 rounded-lg px-1.5 py-1 text-left transition-colors hover:bg-white/5 focus:outline-none focus:ring-2 focus:ring-green-500"
          aria-label={openLabel}
        >
          <p className="truncate text-sm font-semibold text-white">{callTitle(call)}</p>
          <p className="flex items-center gap-1.5 text-xs text-gray-400">
            <span
              className={`h-2 w-2 shrink-0 rounded-full ${connecting || !isLive ? "animate-pulse bg-amber-400" : "bg-spotify-green"}`}
              aria-hidden="true"
            />
            <span className="truncate">{connecting ?? (isLive ? "Discord call" : "Not live")}</span>
          </p>
        </button>

        <SelfControls
          selfMute={state.selfMute}
          selfDeaf={state.selfDeaf}
          isLive={isLive}
          onMute={onMute}
          onDeafen={onDeafen}
          sizeClassName="h-10 w-10"
        />

        <button
          onClick={() => void onLeave()}
          disabled={!isLive}
          className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full bg-red-600 text-white transition-colors hover:bg-red-500 disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-red-400"
          aria-label="Leave the call"
        >
          <PhoneOff className="h-5 w-5" />
        </button>
      </div>

      <button
        onClick={onOpen}
        className="block w-full rounded-b-xl border-t border-white/10 px-2.5 py-1.5 text-left transition-colors hover:bg-white/5 focus:outline-none focus:ring-2 focus:ring-inset focus:ring-green-500"
        aria-label={openLabel}
      >
        <ul className="space-y-0.5">
          {rows.map((p) => (
            <CallBoxRow key={p.user.id} participant={p} />
          ))}
        </ul>
        {hidden > 0 && <p className="mt-0.5 pl-8 text-xs text-gray-400">+{hidden} more</p>}
      </button>
    </div>
  );
}

/** One person: avatar with speaking ring, name, and their mute state. */
function CallBoxRow({ participant }: { participant: DiscordParticipant }) {
  const { user, isMuted, isSelfMuted, isSelfDeafened, isSpeaking } = participant;

  return (
    <li className="flex items-center gap-2">
      <DiscordAvatar user={user} isSpeaking={isSpeaking} sizeClassName="h-6 w-6 text-[10px]" />
      <span className={`min-w-0 flex-1 truncate text-sm ${isMuted ? "text-gray-500 line-through" : "text-gray-100"}`}>
        {user.displayName}
      </span>
      <span className="flex shrink-0 items-center gap-1">
        {/* Deafened implies muted in Discord, so it replaces the mic icon. */}
        {isSelfDeafened ? (
          <HeadphoneOff className="h-3.5 w-3.5 text-red-400" aria-label="Deafened" />
        ) : (
          isSelfMuted && <MicOff className="h-3.5 w-3.5 text-red-400" aria-label="Microphone muted" />
        )}
        {isMuted && <VolumeX className="h-3.5 w-3.5 text-amber-400" aria-label="Muted for you" />}
      </span>
    </li>
  );
}
