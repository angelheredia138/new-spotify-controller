import { ChevronDown, PhoneOff } from "lucide-react";
import type { DiscordState } from "../../models/discord";
import { describeConnection } from "../../context/discordReducer";
import { ParticipantRow } from "./ParticipantRow";
import { SelfControls } from "./SelfControls";

/** Props for the CallSheet component. */
export interface CallSheetProps {
  /** The state; its call must be non-null. */
  state: DiscordState;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  /** Dismisses the sheet (the call box remains). */
  onClose: () => void;
  onLeave: () => Promise<void>;
  onMute: (mute: boolean) => Promise<void>;
  onDeafen: (deaf: boolean) => Promise<void>;
  onUserVolume: (userId: string, volume: number) => Promise<void>;
  onUserMute: (userId: string, mute: boolean) => Promise<void>;
}

/**
 * The in-call bottom sheet: self controls, leave, and one row per participant. Built
 * from the pushed participant list on every render — per-person settings only apply to
 * people in the call, so there is no stored roster to drift.
 */
export function CallSheet({
  state,
  isLive,
  onClose,
  onLeave,
  onMute,
  onDeafen,
  onUserVolume,
  onUserMute,
}: CallSheetProps) {
  const call = state.call;
  if (!call) {
    return null;
  }

  const connecting = describeConnection(state.connectionState);
  const kind = call.channelType === 3 ? "Group call" : call.channelType === 1 ? "Direct call" : "Voice channel";

  return (
    <div className="fixed inset-0 z-40 flex flex-col justify-end" role="dialog" aria-modal="true" aria-label="Discord call">
      <button
        className="absolute inset-0 bg-black/50"
        onClick={onClose}
        aria-label="Close call controls"
        tabIndex={-1}
      />

      <div
        className={`relative max-h-[85vh] overflow-y-auto rounded-t-2xl border-t border-gray-700 bg-gray-900/95 px-4 pb-6 pt-3 shadow-2xl backdrop-blur-md transition-opacity sm:px-6 ${
          isLive ? "" : "opacity-60"
        }`}
      >
        <div className="mx-auto max-w-2xl">
          <div className="mb-3 flex items-center justify-between">
            <div>
              <p className="text-lg font-semibold text-white">{call.name || kind}</p>
              <p className="text-xs text-gray-400">
                {connecting ?? `${call.participants.length} in call`}
              </p>
            </div>
            <button
              onClick={onClose}
              className="flex h-12 w-12 items-center justify-center rounded-full text-gray-300 hover:bg-gray-800 focus:outline-none focus:ring-2 focus:ring-green-500"
              aria-label="Close call controls"
              autoFocus
            >
              <ChevronDown className="h-6 w-6" />
            </button>
          </div>

          <div className="mb-4 flex items-center gap-3">
            <SelfControls
              selfMute={state.selfMute}
              selfDeaf={state.selfDeaf}
              isLive={isLive}
              onMute={onMute}
              onDeafen={onDeafen}
              sizeClassName="h-14 w-14"
            />
            <div className="flex-1" />
            <button
              onClick={() => void onLeave()}
              disabled={!isLive}
              className="flex h-14 items-center gap-2 rounded-full bg-red-600 px-6 font-medium text-white transition-colors hover:bg-red-500 active:bg-red-700 disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-red-400"
            >
              <PhoneOff className="h-5 w-5" />
              Leave
            </button>
          </div>

          <ul className="divide-y divide-gray-800" aria-label="People in the call">
            {call.participants.map((participant) => (
              <ParticipantRow
                key={participant.user.id}
                participant={participant}
                isLive={isLive}
                onVolume={onUserVolume}
                onMute={onUserMute}
              />
            ))}
          </ul>
        </div>
      </div>
    </div>
  );
}
