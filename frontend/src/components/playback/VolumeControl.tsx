import { type ChangeEvent, useCallback } from "react";
import { Volume2, VolumeX } from "lucide-react";

/** Props for the VolumeControl component. */
interface VolumeControlProps {
  /** Current volume value (0–100). */
  volume: number;
  /** Whether playback is muted. */
  isMuted: boolean;
  /** Called when the slider value changes. */
  onVolumeChange: (newVolume: number) => void;
  /** Called when the mute/unmute button is clicked. */
  onMuteToggle: () => void;
  /**
   * "compact" is the slim hover-revealed slider of the player; "touch" is thicker with
   * an always-visible thumb, for dragging with a finger on the home screen.
   */
  variant?: "compact" | "touch";
}

/**
 * Volume slider with mute/unmute toggle.
 *
 * - Range input (0–100) with a Spotify-green gradient fill.
 * - Speaker icon toggles between muted (VolumeX) and normal (Volume2).
 * - Layout: [icon] [slider]
 */
export function VolumeControl({
  volume,
  isMuted,
  onVolumeChange,
  onMuteToggle,
  variant = "compact",
}: VolumeControlProps) {
  const isTouch = variant === "touch";
  const handleChange = useCallback(
    (e: ChangeEvent<HTMLInputElement>) => {
      onVolumeChange(Number(e.target.value));
    },
    [onVolumeChange],
  );

  /** Inline gradient for the slider track fill effect. */
  const sliderBackground = {
    background: `linear-gradient(to right, #1DB954 0%, #1DB954 ${volume}%, #4B5563 ${volume}%, #4B5563 100%)`,
  };

  return (
    <div className={`flex items-center ${isTouch ? "gap-3" : "gap-2"}`}>
      {/* Mute / unmute button */}
      <button
        onClick={onMuteToggle}
        className="rounded-full p-1 text-gray-300 transition-colors hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label={isMuted ? "Unmute" : "Mute"}
      >
        {isMuted ? (
          <VolumeX className="h-5 w-5" />
        ) : (
          <Volume2 className="h-5 w-5" />
        )}
      </button>

      {/* Volume slider */}
      <input
        type="range"
        min={0}
        max={100}
        value={volume}
        onChange={handleChange}
        className={`${isTouch ? "volume-slider-touch h-2 w-36" : "volume-slider h-1 w-24"} cursor-pointer appearance-none rounded-full outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black`}
        style={sliderBackground}
        aria-label="Volume"
      />
    </div>
  );
}
