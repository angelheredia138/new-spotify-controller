import { useCallback, useEffect, useRef, useState } from "react";
import type { PcAudioSession } from "../../models/pc";
import * as pcService from "../../services/pcService";
import { ApiError } from "../../services/apiError";
import { useVolumeControl } from "../../hooks/useVolumeControl";
import { VolumeControl } from "../playback/VolumeControl";

/**
 * How often the app list is refreshed while the mixer is open. Windows can report app
 * volumes as events, but watching every app's session would make the agent heavier for
 * a screen that's rarely open; asking while it's on screen is enough.
 */
const REFRESH_MS = 3_000;

/** After a change, how soon to read the list back. */
const AFTER_CHANGE_MS = 400;

/** The PC answers on the LAN: a short rest is enough before sending. */
const SESSION_DEBOUNCE_MS = 80;

/** Props for the Mixer component. */
interface MixerProps {
  /** Whether the PC is live; the list is only fetched while it is. */
  isLive: boolean;
}

/**
 * The per-app mixer: every app playing on the PC's default output, with its own volume
 * and mute. Refreshed only while it's on screen.
 */
export function Mixer({ isLive }: MixerProps) {
  const [sessions, setSessions] = useState<PcAudioSession[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const refreshTimer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const load = useCallback(async () => {
    try {
      setSessions(await pcService.getSessions());
      setError(null);
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Couldn't reach the Pi.");
    }
  }, []);

  useEffect(() => {
    if (!isLive) {
      return;
    }

    const first = setTimeout(() => void load(), 0);
    const interval = setInterval(() => void load(), REFRESH_MS);
    return () => {
      clearTimeout(first);
      clearInterval(interval);
      if (refreshTimer.current !== null) {
        clearTimeout(refreshTimer.current);
      }
    };
  }, [isLive, load]);

  /** Reads the list back shortly after a change, so it shows what Windows applied. */
  const refreshSoon = useCallback(() => {
    if (refreshTimer.current !== null) {
      clearTimeout(refreshTimer.current);
    }
    refreshTimer.current = setTimeout(() => void load(), AFTER_CHANGE_MS);
  }, [load]);

  if (!isLive) {
    return <p className="text-sm text-gray-400">The mixer needs the PC.</p>;
  }

  if (sessions === null) {
    return <p className="text-sm text-gray-400">{error ?? "Loading apps…"}</p>;
  }

  if (sessions.length === 0) {
    return <p className="text-sm text-gray-400">No apps are using sound.</p>;
  }

  return (
    <ul className="flex flex-col gap-3">
      {sessions.map((session) => (
        <MixerRow key={session.id} session={session} onChanged={refreshSoon} />
      ))}
      {error && <li className="text-xs text-amber-300">{error}</li>}
    </ul>
  );
}

/** One app's row: name, whether it's playing, and its volume. */
function MixerRow({ session, onChanged }: { session: PcAudioSession; onChanged: () => void }) {
  const send = useCallback(
    async (volume: number) => {
      await pcService.setSessionVolume(session.id, volume);
      onChanged();
    },
    [session.id, onChanged],
  );

  const slider = useVolumeControl(session.volume, { send, debounceMs: SESSION_DEBOUNCE_MS });

  const toggleMute = useCallback(() => {
    void pcService
      .setSessionMute(session.id, !session.isMuted)
      .catch(() => undefined)
      .finally(onChanged);
  }, [session.id, session.isMuted, onChanged]);

  return (
    <li className="rounded-xl bg-white/[0.05] px-3 py-2 ring-1 ring-white/10">
      <div className="mb-1 flex items-center gap-2">
        <span
          className={`h-2 w-2 shrink-0 rounded-full ${session.isActive ? "bg-accent-light" : "bg-gray-600"}`}
          aria-label={session.isActive ? "Playing" : "Quiet"}
        />
        <p className="truncate text-sm font-medium text-white">{session.name}</p>
      </div>
      <VolumeControl
        volume={slider.volume}
        isMuted={session.isMuted || slider.volume === 0}
        onVolumeChange={slider.onVolumeChange}
        onMuteToggle={toggleMute}
        variant="wide"
        label={`${session.name} volume`}
      />
    </li>
  );
}
