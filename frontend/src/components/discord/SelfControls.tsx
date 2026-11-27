import { Headphones, HeadphoneOff, Mic, MicOff } from "lucide-react";

/** Props for the SelfControls component. */
export interface SelfControlsProps {
  /** Self mute; null when unknown. */
  selfMute: boolean | null;
  /** Self deafen; null when unknown. */
  selfDeaf: boolean | null;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  onMute: (mute: boolean) => Promise<void>;
  onDeafen: (deaf: boolean) => Promise<void>;
  /** Button size classes. */
  sizeClassName?: string;
}

/**
 * The user's own mute and deafen toggles. Deafened implies muted in Discord, so the
 * microphone shows muted while deafened even though Discord reports mute separately.
 */
export function SelfControls({
  selfMute,
  selfDeaf,
  isLive,
  onMute,
  onDeafen,
  sizeClassName = "h-12 w-12",
}: SelfControlsProps) {
  const micOff = selfMute === true || selfDeaf === true;
  const deafened = selfDeaf === true;
  const base = `${sizeClassName} flex shrink-0 items-center justify-center rounded-full transition-colors disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-green-500`;

  return (
    <>
      <button
        onClick={() => void onMute(!micOff)}
        disabled={!isLive || selfMute === null || deafened}
        aria-pressed={micOff}
        aria-label={micOff ? "Unmute microphone" : "Mute microphone"}
        className={`${base} ${micOff ? "bg-red-600/90 text-white" : "bg-gray-800 text-white hover:bg-gray-700"}`}
      >
        {micOff ? <MicOff className="h-5 w-5" /> : <Mic className="h-5 w-5" />}
      </button>
      <button
        onClick={() => void onDeafen(!deafened)}
        disabled={!isLive || selfDeaf === null}
        aria-pressed={deafened}
        aria-label={deafened ? "Undeafen" : "Deafen"}
        className={`${base} ${deafened ? "bg-red-600/90 text-white" : "bg-gray-800 text-white hover:bg-gray-700"}`}
      >
        {deafened ? <HeadphoneOff className="h-5 w-5" /> : <Headphones className="h-5 w-5" />}
      </button>
    </>
  );
}
