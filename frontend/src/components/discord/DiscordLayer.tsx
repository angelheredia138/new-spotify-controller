import { useState } from "react";
import { useDiscord } from "../../hooks/useDiscord";
import { ErrorMessage } from "../ErrorMessage";
import { CallBar } from "./CallBar";
import { CallSheet } from "./CallSheet";
import { DiscordStatus } from "./DiscordStatus";
import { IncomingCallOverlay } from "./IncomingCallOverlay";

/**
 * Everything Discord on the playback page: the status pill and call bar at the top
 * centre, the call sheet, the incoming-call overlay, and command errors. Renders nothing
 * when Discord control is disabled, and nothing while idle and healthy, so the playback
 * design is untouched until there is something to show.
 */
export function DiscordLayer() {
  const discord = useDiscord();

  // The sheet belongs to one call: remembering which means a new call never opens with
  // the sheet already up, without an effect to reset it.
  const [sheetChannelId, setSheetChannelId] = useState<string | null>(null);

  const state = discord.state;
  if (!state || discord.isDisabled) {
    return null;
  }

  const call = state.call;
  const incoming = state.incomingCall;
  const sheetOpen = call !== null && sheetChannelId === call.channelId;

  return (
    <>
      {(discord.status || call) && (
        <div className="absolute left-1/2 top-4 z-30 flex -translate-x-1/2 flex-col items-center gap-2">
          {discord.status && <DiscordStatus status={discord.status} />}
          {call && (
            <div className={discord.isStale ? "opacity-60" : undefined}>
              <CallBar
                state={state}
                isLive={discord.isLive}
                onOpen={() => setSheetChannelId(call.channelId)}
                onMute={discord.setSelfMute}
                onDeafen={discord.setSelfDeafen}
              />
            </div>
          )}
        </div>
      )}

      {discord.error && (
        <div className="absolute bottom-28 left-1/2 z-50 w-[min(28rem,90vw)] -translate-x-1/2">
          <ErrorMessage message={discord.error} onDismiss={discord.clearError} />
        </div>
      )}

      {sheetOpen && (
        <CallSheet
          state={state}
          isLive={discord.isLive}
          onClose={() => setSheetChannelId(null)}
          onLeave={discord.leave}
          onMute={discord.setSelfMute}
          onDeafen={discord.setSelfDeafen}
          onUserVolume={discord.setUserVolume}
          onUserMute={discord.setUserMute}
        />
      )}

      {incoming && (
        <IncomingCallOverlay
          key={incoming.channelId}
          call={incoming}
          isLive={discord.isLive}
          onAnswer={discord.answer}
          onDecline={discord.dismissIncoming}
        />
      )}
    </>
  );
}
