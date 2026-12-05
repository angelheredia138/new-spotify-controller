import { Phone, PhoneOff } from "lucide-react";
import { useDiscord } from "../../hooks/useDiscord";
import { callTitle } from "../../utils/discordCall";
import { SelfControls } from "../discord/SelfControls";

/**
 * Whether the home screen has a Discord tile right now: only during a call. Out of a
 * call there is nothing on it to do (calls are joined on the PC), so it steps aside.
 */
// eslint-disable-next-line react-refresh/only-export-components
export function useDiscordTileShown(): boolean {
  const discord = useDiscord();
  return !discord.isDisabled && discord.state?.call != null;
}

/**
 * The home screen's Discord tile, shown during a call: who it's with (a tap opens the
 * call sheet), then mute, deafen and leave. One slim row, a little wider than the
 * other tiles so the three buttons fit beside the name.
 */
export function DiscordTile() {
  const discord = useDiscord();
  const state = discord.isDisabled ? null : discord.state;
  const call = state?.call ?? null;

  if (!state || !call) {
    return null;
  }

  return (
    <div
      className={`flex h-18 w-full items-center gap-2 rounded-2xl bg-accent/15 pl-2 pr-2.5 ring-1 ring-accent/40 ${
        discord.isStale ? "opacity-60" : ""
      }`}
    >
      <button
        onClick={discord.openCallSheet}
        className="flex h-full min-w-0 flex-1 items-center gap-2.5 rounded-xl pl-1.5 text-left focus:outline-none focus:ring-2 focus:ring-accent"
        aria-label={`Open the call with ${callTitle(call)}`}
      >
        <Phone className="h-6 w-6 shrink-0 text-accent-light" strokeWidth={1.75} aria-hidden />
        <div className="min-w-0">
          <p className="truncate text-[15px] font-semibold leading-5 text-white">In call</p>
          <p className="truncate text-xs text-gray-400">{callTitle(call)}</p>
        </div>
      </button>

      <SelfControls
        selfMute={state.selfMute}
        selfDeaf={state.selfDeaf}
        isLive={discord.isLive}
        onMute={discord.setSelfMute}
        onDeafen={discord.setSelfDeafen}
        sizeClassName="h-10 w-10"
      />
      <button
        onClick={() => void discord.leave()}
        disabled={!discord.isLive}
        className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full bg-red-600 text-white transition-colors hover:bg-red-500 disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-red-400"
        aria-label="Leave the call"
      >
        <PhoneOff className="h-5 w-5" />
      </button>
    </div>
  );
}
