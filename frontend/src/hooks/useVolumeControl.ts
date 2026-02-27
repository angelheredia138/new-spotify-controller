import { useState, useRef, useCallback, useEffect } from "react";
import * as spotifyService from "../services/spotifyService";

/** Debounce delay (ms) before sending a volume API call. */
const DEBOUNCE_MS = 300;

/** Return type of the useVolumeControl hook. */
interface UseVolumeControlReturn {
  /** Current volume value (0–100). */
  volume: number;
  /** Whether playback is muted (volume === 0). */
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
 *
 * @param initialVolume — the initial volume from the PlaybackContext.
 */
export function useVolumeControl(
  initialVolume: number,
): UseVolumeControlReturn {
  const [volume, setVolume] = useState(initialVolume);
  const previousVolumeRef = useRef(initialVolume > 0 ? initialVolume : 50);
  const lastSuccessfulVolume = useRef(initialVolume);
  const debounceRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  // Sync with context when initial volume changes (e.g. after a full sync)
  const hasInitialized = useRef(false);
  useEffect(() => {
    if (!hasInitialized.current) {
      hasInitialized.current = true;
      setVolume(initialVolume);
      lastSuccessfulVolume.current = initialVolume;
      if (initialVolume > 0) {
        previousVolumeRef.current = initialVolume;
      }
    }
  }, [initialVolume]);

  // Cleanup debounce timeout on unmount
  useEffect(() => {
    return () => {
      if (debounceRef.current !== null) {
        clearTimeout(debounceRef.current);
      }
    };
  }, []);

  /** Sends the volume to the API, rolling back on failure. */
  const sendVolumeToApi = useCallback(async (newVolume: number) => {
    try {
      await spotifyService.setVolume(newVolume);
      lastSuccessfulVolume.current = newVolume;
    } catch {
      // Rollback to last successful value
      setVolume(lastSuccessfulVolume.current);
    }
  }, []);

  const onVolumeChange = useCallback(
    (newVolume: number) => {
      // Optimistic UI update
      setVolume(newVolume);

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
      }, DEBOUNCE_MS);
    },
    [sendVolumeToApi],
  );

  const onMuteToggle = useCallback(() => {
    if (volume === 0) {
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
  }, [volume, sendVolumeToApi]);

  return {
    volume,
    isMuted: volume === 0,
    onVolumeChange,
    onMuteToggle,
  };
}
