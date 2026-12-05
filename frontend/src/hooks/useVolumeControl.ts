import { useState, useRef, useCallback, useEffect } from "react";
import * as spotifyService from "../services/spotifyService";

/** Debounce delay (ms) before sending a volume API call. */
const DEFAULT_DEBOUNCE_MS = 300;

/**
 * Grace period (ms) after a volume write settles during which server volume is
 * still ignored. Spotify keeps reporting the old value for a moment after a
 * successful write; adopting it would snap the slider backwards.
 */
const SETTLE_MS = 1_500;

/** Volume restored by unmute when no real volume has ever been observed. */
const FALLBACK_RESTORE_VOLUME = 50;

/** Where the volume goes, and how eagerly. */
export interface VolumeControlOptions {
  /** Sends a volume (0–100). Defaults to Spotify's. */
  send?: (volume: number) => Promise<void>;
  /**
   * How long the slider must rest before a write is sent. Spotify's API is rate
   * limited, hence 300 ms by default; the PC answers on the LAN and can take less.
   */
  debounceMs?: number;
}

/** Return type of the useVolumeControl hook. */
interface UseVolumeControlReturn {
  /** Current volume value. Renders as 0 until real volume data has arrived. */
  volume: number;
  /** Whether playback is muted. */
  isMuted: boolean;
  /** Handler for slider input changes — updates UI immediately, debounces API call. */
  onVolumeChange: (newVolume: number) => void;
  /** Toggles mute/unmute. Mute saves current volume and sets to 0; unmute restores. */
  onMuteToggle: () => void;
}

/**
 * Manages volume slider state, debounced API calls, and mute/unmute.
 *
 * - Slider updates are optimistic — the UI reflects the new value immediately.
 * - API calls are debounced: only fires after 300ms of no movement.
 * - On API error, the slider rolls back to the last known-good volume.
 * - Mute saves the current volume, sets to 0. Unmute restores the saved volume.
 * - Server volume is adopted continuously, so changing volume on the PC is
 *   reflected here — except while the user is working the slider or a debounced
 *   write has yet to settle.
 *
 * @param serverVolume — volume reported by the backend, or null before the first
 *   sync lands. While null the slider shows a neutral 0 rather than a fabricated
 *   value the user's first drag would jump to.
 * @param options — where the volume goes (Spotify unless told otherwise).
 */
export function useVolumeControl(
  serverVolume: number | null,
  { send = spotifyService.setVolume, debounceMs = DEFAULT_DEBOUNCE_MS }: VolumeControlOptions = {},
): UseVolumeControlReturn {
  const [volume, setVolume] = useState<number | null>(serverVolume);
  const previousVolumeRef = useRef(
    serverVolume && serverVolume > 0 ? serverVolume : FALLBACK_RESTORE_VOLUME,
  );
  const lastSuccessfulVolume = useRef<number | null>(serverVolume);
  const debounceRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  // `Date.now()` before which server volume must not overwrite the local value.
  const suppressUntilRef = useRef(0);

  /** Marks the user as being in control of the slider for the given window. */
  const suppressServerVolumeFor = useCallback((ms: number) => {
    suppressUntilRef.current = Math.max(
      suppressUntilRef.current,
      Date.now() + ms,
    );
  }, []);

  // Adopt server volume whenever the user is not driving the slider.
  useEffect(() => {
    if (serverVolume === null) return;
    if (Date.now() < suppressUntilRef.current) return;

    setVolume(serverVolume);
    lastSuccessfulVolume.current = serverVolume;
    if (serverVolume > 0) {
      previousVolumeRef.current = serverVolume;
    }
  }, [serverVolume]);

  // Cleanup debounce timeout on unmount
  useEffect(() => {
    return () => {
      if (debounceRef.current !== null) {
        clearTimeout(debounceRef.current);
      }
    };
  }, []);

  /** Sends the volume to the API, rolling back on failure. */
  const sendVolumeToApi = useCallback(
    async (newVolume: number) => {
      try {
        await send(newVolume);
        lastSuccessfulVolume.current = newVolume;
      } catch {
        // Rollback to last successful value
        setVolume(lastSuccessfulVolume.current);
      } finally {
        // Spotify reports the old value for a beat after the write lands.
        suppressServerVolumeFor(SETTLE_MS);
      }
    },
    [send, suppressServerVolumeFor],
  );

  const onVolumeChange = useCallback(
    (newVolume: number) => {
      // Optimistic UI update
      setVolume(newVolume);
      suppressServerVolumeFor(debounceMs + SETTLE_MS);

      // Track non-zero volume for mute/unmute restore
      if (newVolume > 0) {
        previousVolumeRef.current = newVolume;
      }

      // Debounce the API call
      if (debounceRef.current !== null) {
        clearTimeout(debounceRef.current);
      }
      debounceRef.current = setTimeout(() => {
        void sendVolumeToApi(newVolume);
      }, debounceMs);
    },
    [sendVolumeToApi, suppressServerVolumeFor, debounceMs],
  );

  const onMuteToggle = useCallback(() => {
    suppressServerVolumeFor(debounceMs + SETTLE_MS);

    if (volume === 0 || volume === null) {
      // Unmute — restore previous volume
      const restored = previousVolumeRef.current;
      setVolume(restored);
      void sendVolumeToApi(restored);
    } else {
      // Mute — save current volume, set to 0
      previousVolumeRef.current = volume;
      setVolume(0);
      void sendVolumeToApi(0);
    }
  }, [volume, sendVolumeToApi, suppressServerVolumeFor, debounceMs]);

  return {
    // Before any real volume is known the slider sits at a neutral zero.
    volume: volume ?? 0,
    isMuted: volume === 0,
    onVolumeChange,
    onMuteToggle,
  };
}
