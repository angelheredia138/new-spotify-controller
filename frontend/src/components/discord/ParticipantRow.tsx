import { HeadphoneOff, MicOff, Volume2, VolumeX } from "lucide-react";
import type { DiscordParticipant } from "../../models/discord";
import { DiscordAvatar } from "./DiscordAvatar";
import { VolumeStepper } from "./VolumeStepper";

/** Props for the ParticipantRow component. */
export interface ParticipantRowProps {
  /** The participant. */
  participant: DiscordParticipant;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  /** Sets how loud the user hears them. */
  onVolume: (userId: string, volume: number) => Promise<void>;
  /** Locally mutes or unmutes them. */
  onMute: (userId: string, mute: boolean) => Promise<void>;
}

/**
 * One person in the call: avatar with speaking ring, name, their own mute and deafen
 * state, and — for everyone but the user — local mute and volume.
 */
export function ParticipantRow({ participant, isLive, onVolume, onMute }: ParticipantRowProps) {
  const { user, isSelf, isMuted, isSelfMuted, isSelfDeafened, isSpeaking, volume } = participant;

  return (
    <li className="flex items-center gap-3 py-2">
      <DiscordAvatar user={user} isSpeaking={isSpeaking} />

      <div className="min-w-0 flex-1">
        <p className={`truncate font-medium ${isMuted ? "text-gray-500 line-through" : "text-white"}`}>
          {user.displayName}
          {isSelf && <span className="ml-2 text-xs font-normal text-gray-400">(you)</span>}
        </p>
        <div className="mt-0.5 flex items-center gap-2 text-gray-400">
          {isSelfMuted && <MicOff className="h-3.5 w-3.5" aria-label="Microphone muted" />}
          {isSelfDeafened && <HeadphoneOff className="h-3.5 w-3.5" aria-label="Deafened" />}
          {isMuted && <span className="text-xs text-amber-400">Muted for you</span>}
        </div>
      </div>

      {!isSelf && (
        <>
          <button
            onClick={() => void onMute(user.id, !isMuted)}
            disabled={!isLive}
            aria-pressed={isMuted}
            className={`flex h-12 w-12 shrink-0 items-center justify-center rounded-full transition-colors disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-green-500 ${
              isMuted ? "bg-amber-500/20 text-amber-400" : "bg-gray-800 text-white hover:bg-gray-700"
            }`}
            aria-label={isMuted ? `Unmute ${user.displayName} for you` : `Mute ${user.displayName} for you`}
          >
            {isMuted ? <VolumeX className="h-5 w-5" /> : <Volume2 className="h-5 w-5" />}
          </button>

          <VolumeStepper
            value={volume}
            onCommit={(next) => onVolume(user.id, next)}
            disabled={!isLive || isMuted}
            label={user.displayName}
          />
        </>
      )}
    </li>
  );
}
