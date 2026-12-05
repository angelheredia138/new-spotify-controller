import { Phone, PhoneOff } from "lucide-react";
import { useDiscord } from "../../hooks/useDiscord";
import { callTitle, idleTileDetail } from "../../utils/discordCall";
import { SelfControls } from "../discord/SelfControls";
import { HubTile } from "./HubTile";

/**
 * The home screen's Discord tile. In a call it becomes the call's controls: mute,
 * deafen and leave, with the rest of the tile opening the call sheet. Out of a call it
 * only says whether Discord can be reached.
 */
export function DiscordTile() {
  const discord = useDiscord();
  const state = discord.isDisabled ? null : discord.state;
  const call = state?.call ?? null;

  if (!state || !call) {
    return <HubTile icon={Phone} label="Discord" detail={idleTileDetail(discord.state, discord.isDisabled)} />;
  }

  return (
    <div
      className={`flex h-28 w-full flex-col justify-between rounded-2xl bg-green-500/15 p-2.5 ring-1 ring-green-500/40 ${
        discord.isStale ? "opacity-60" : ""
      }`}
    >
      <button
        onClick={discord.openCallSheet}
        className="-m-1 flex min-w-0 flex-1 items-start gap-2 rounded-xl p-1 text-left focus:outline-none focus:ring-2 focus:ring-green-500"
        aria-label={`Open the call with ${callTitle(call)}`}
      >
        <Phone className="mt-0.5 h-5 w-5 shrink-0 text-green-400" strokeWidth={1.75} aria-hidden />
        <div className="min-w-0">
          <p className="truncate text-sm font-semibold text-white">In call</p>
          <p className="truncate text-xs text-gray-400">{callTitle(call)}</p>
        </div>
      </button>

      <div className="flex items-center justify-between">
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
    </div>
  );
}
