import { useCallback } from "react";
import { usePc } from "./usePc";
import { useVolumeControl } from "./useVolumeControl";

/** The PC answers on the LAN: a short rest is enough before sending. */
const MASTER_DEBOUNCE_MS = 80;

/** What a volume slider needs, for the PC's master volume. */
export interface MasterVolume {
  /** Whether the PC's volume can be shown and changed right now. */
  isAvailable: boolean;
  volume: number;
  isMuted: boolean;
  onVolumeChange: (volume: number) => void;
  onMuteToggle: () => void;
}

/**
 * The PC's master volume as a slider. Uses Windows' own mute rather than dragging the
 * volume to zero, and unmutes when the slider is moved, as Windows' slider does.
 */
export function useMasterVolume(): MasterVolume {
  const { audio, isLive, setVolume, setMute } = usePc();
  const isMuted = audio?.isMuted ?? false;

  const send = useCallback(
    async (volume: number) => {
      if (isMuted && volume > 0) {
        await setMute(false);
      }
      await setVolume(volume);
    },
    [isMuted, setMute, setVolume],
  );

  const slider = useVolumeControl(isLive && audio ? audio.volume : null, {
    send,
    debounceMs: MASTER_DEBOUNCE_MS,
  });

  const onMuteToggle = useCallback(() => {
    void setMute(!isMuted);
  }, [isMuted, setMute]);

  return {
    isAvailable: isLive && audio !== null,
    volume: slider.volume,
    isMuted: isMuted || slider.volume === 0,
    onVolumeChange: slider.onVolumeChange,
    onMuteToggle,
  };
}
