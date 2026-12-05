import { PhoneOff } from "lucide-react";
import { useDiscord } from "../../hooks/useDiscord";
import { callTitle } from "../../utils/discordCall";
import { SelfControls } from "../discord/SelfControls";
import { DiscordIcon } from "./TileIcons";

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
 * The home screen's Discord tile, shown during a call: a highlighted tile with Discord's
 * logo (a tap opens the call sheet) and the three buttons, mute, deafen and leave. Who
 * is in the call shows in the top-left box, so the tile carries no words.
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
      className={`flex h-18 w-full items-center justify-between gap-1.5 rounded-2xl bg-accent/15 px-2 ring-1 ring-accent/40 ${
        discord.isStale ? "opacity-60" : ""
      }`}
    >
      <button
        onClick={discord.openCallSheet}
        className="flex h-full min-w-9 flex-1 items-center justify-center rounded-xl focus:outline-none focus:ring-2 focus:ring-accent"
        aria-label={`Open the call with ${callTitle(call)}`}
      >
        <DiscordIcon className="h-7 w-7 shrink-0 text-accent-light" />
      </button>

      <SelfControls
        selfMute={state.selfMute}
        selfDeaf={state.selfDeaf}
        isLive={discord.isLive}
        onMute={discord.setSelfMute}
        onDeafen={discord.setSelfDeafen}
        sizeClassName="h-9 w-9"
      />
      <button
        onClick={() => void discord.leave()}
        disabled={!discord.isLive}
        className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-red-600 text-white transition-colors hover:bg-red-500 disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-red-400"
        aria-label="Leave the call"
      >
        <PhoneOff className="h-5 w-5" />
      </button>
    </div>
  );
}
