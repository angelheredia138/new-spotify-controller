import { useState, type ReactNode } from "react";
import { useDiscord } from "../../hooks/useDiscord";
import { ErrorMessage } from "../ErrorMessage";
import { CallBox } from "./CallBox";
import { CallSheet } from "./CallSheet";
import { DiscordStatus } from "./DiscordStatus";
import type { DiscordNotification } from "../../models/discord";
import { IncomingCallOverlay } from "./IncomingCallOverlay";
import { NotificationToasts } from "./NotificationToasts";
import { OngoingCallChip } from "./OngoingCallChip";

/** Props for the DiscordLayer component. */
export interface DiscordLayerProps {
  /**
   * The page's own top-left content (the playback error), stacked under the call box
   * so the two never overlap. Shown even when Discord control is disabled.
   */
  children?: ReactNode;
}

/** How many calls-in-progress chips to show at once; the most recent come first. */
const MAX_ONGOING_CHIPS = 2;

const NO_NOTIFICATIONS: DiscordNotification[] = [];

/**
 * Everything Discord on the playback page: the call box and calls-in-progress chips in
 * the top-left corner, message toasts beside them, the status pill at the top centre, the call sheet, the
 * incoming-call overlay, and command errors. While idle and healthy it shows nothing,
 * so the playback design is untouched until there is something to show.
 */
export function DiscordLayer({ children }: DiscordLayerProps) {
  const discord = useDiscord();

  const state = discord.isDisabled ? null : discord.state;
  const call = state?.call ?? null;

  // The sheet belongs to one call. It is forgotten whenever the call changes, including
  // leaving, so answering or rejoining never brings it back up by itself (it did when
  // rejoining the channel it was last open for). Reset while rendering, not in an effect.
  const [sheetChannelId, setSheetChannelId] = useState<string | null>(null);
  const [seenCallId, setSeenCallId] = useState<string | null>(call?.channelId ?? null);
  if ((call?.channelId ?? null) !== seenCallId) {
    setSeenCallId(call?.channelId ?? null);
    setSheetChannelId(null);
  }

  const incoming = state?.incomingCall ?? null;
  const ongoing = state?.ongoingCalls?.slice(0, MAX_ONGOING_CHIPS) ?? [];
  const sheetOpen = call !== null && sheetChannelId === call.channelId;
  const hasCorner = call !== null || ongoing.length > 0 || Boolean(children);
  // A stable empty list: a fresh [] on every render would look like a new push.
  const notifications = state ? (state.notifications ?? NO_NOTIFICATIONS) : null;

  return (
    <>
      {/* The corner column, and message toasts to its right (in the corner when it's empty). */}
      <div className="pointer-events-none absolute left-4 top-4 z-30 flex items-start gap-3">
        {hasCorner && (
          // data-discord-corner: pages with content in this corner measure it to keep clear.
          <div data-discord-corner className="pointer-events-auto flex max-w-sm flex-col items-start gap-2">
            {state && call && (
              <div className={discord.isStale ? "opacity-60" : undefined}>
                <CallBox
                  state={state}
                  isLive={discord.isLive}
                  onOpen={() => setSheetChannelId(call.channelId)}
                  onMute={discord.setSelfMute}
                  onDeafen={discord.setSelfDeafen}
                  onLeave={discord.leave}
                />
              </div>
            )}

            {ongoing.map((c) => (
              <div key={c.channelId} className={discord.isStale ? "opacity-60" : undefined}>
                <OngoingCallChip call={c} isLive={discord.isLive} onJoin={discord.answer} />
              </div>
            ))}

            {children}
          </div>
        )}

        <NotificationToasts notifications={notifications} isLive={!discord.isStale} />
      </div>

      {state && discord.status && (
        <div className="absolute left-1/2 top-4 z-30 -translate-x-1/2">
          <DiscordStatus status={discord.status} />
        </div>
      )}

      {state && discord.error && (
        <div className="absolute bottom-28 left-1/2 z-50 w-[min(28rem,90vw)] -translate-x-1/2">
          <ErrorMessage message={discord.error} onDismiss={discord.clearError} />
        </div>
      )}

      {state && sheetOpen && (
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
          onIgnore={discord.dismissIncoming}
        />
      )}
    </>
  );
}
