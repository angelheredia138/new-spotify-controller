import { useState } from "react";
import { Phone, PhoneOff } from "lucide-react";
import type { DiscordIncomingCall } from "../../models/discord";
import { AnimatedBackground } from "../playback/AnimatedBackground";
import { DiscordAvatar } from "./DiscordAvatar";

/** Props for the IncomingCallOverlay component. */
export interface IncomingCallOverlayProps {
  /** The ringing call. */
  call: DiscordIncomingCall;
  /** Whether commands can be sent right now. */
  isLive: boolean;
  /** Joins the call. */
  onAnswer: (channelId: string) => Promise<void>;
  /** Stops showing the ring. Discord has no decline; the PC may keep ringing. */
  onDecline: (channelId: string) => Promise<void>;
}

/**
 * Full-screen incoming-call screen: the one interaction allowed to interrupt playback.
 * Uses the playback page's blurred background treatment, with the caller's avatar as
 * the image, so it reads as part of the same design. It disappears on its own when the
 * backend clears the ring — answered, caller hung up, dismissed, or timed out.
 */
export function IncomingCallOverlay({ call, isLive, onAnswer, onDecline }: IncomingCallOverlayProps) {
  const [pending, setPending] = useState<"answer" | "decline" | null>(null);
  const disabled = !isLive || pending !== null;

  const handle = async (action: "answer" | "decline") => {
    setPending(action);
    try {
      await (action === "answer" ? onAnswer(call.channelId) : onDecline(call.channelId));
    } finally {
      setPending(null);
    }
  };

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-labelledby="discord-incoming-caller"
      className="fixed inset-0 z-50 flex items-center justify-center overflow-hidden bg-black"
    >
      <AnimatedBackground imageUrl={call.caller.avatarUrl} swipeDirection="none" />
      <div className="pointer-events-none absolute inset-0 z-10 bg-black/60" />

      <div className="relative z-20 flex flex-col items-center px-6 text-center">
        <div className="relative mb-8">
          <span className="absolute inset-0 animate-ping rounded-full bg-spotify-green/30" aria-hidden="true" />
          <DiscordAvatar user={call.caller} sizeClassName="h-32 w-32 sm:h-40 sm:w-40 text-5xl" />
        </div>

        <p className="mb-2 text-sm font-medium uppercase tracking-[0.2em] text-gray-300">
          Incoming Discord call
        </p>
        <h2 id="discord-incoming-caller" className="mb-12 text-4xl font-bold text-white sm:text-5xl">
          {call.caller.displayName}
        </h2>

        <div className="flex items-start gap-16 sm:gap-24">
          <div className="flex flex-col items-center gap-3">
            <button
              onClick={() => void handle("decline")}
              disabled={disabled}
              className="flex h-20 w-20 items-center justify-center rounded-full bg-red-600 text-white shadow-lg transition-transform hover:bg-red-500 active:scale-95 disabled:opacity-50 focus:outline-none focus:ring-4 focus:ring-red-400/60"
              aria-label={`Decline call from ${call.caller.displayName}`}
            >
              <PhoneOff className="h-9 w-9" />
            </button>
            <span className="text-sm text-gray-300">Decline</span>
          </div>

          <div className="flex flex-col items-center gap-3">
            <button
              onClick={() => void handle("answer")}
              disabled={disabled}
              autoFocus
              className="flex h-20 w-20 items-center justify-center rounded-full bg-spotify-green text-black shadow-lg transition-transform hover:bg-spotify-green-hover active:scale-95 disabled:opacity-50 focus:outline-none focus:ring-4 focus:ring-green-300/60"
              aria-label={`Answer call from ${call.caller.displayName}`}
            >
              {pending === "answer" ? (
                <div className="h-8 w-8 animate-spin rounded-full border-4 border-black/30 border-t-black" />
              ) : (
                <Phone className="h-9 w-9" />
              )}
            </button>
            <span className="text-sm text-gray-300">Answer</span>
          </div>
        </div>

        {!isLive && <p className="mt-8 text-sm text-amber-300">Waiting for the PC…</p>}
      </div>
    </div>
  );
}
