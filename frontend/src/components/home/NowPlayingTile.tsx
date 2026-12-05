import { Music, Pause, Play, SkipForward } from "lucide-react";
import type { CurrentTrack } from "../../models/playback";
import { VolumeControl } from "../playback/VolumeControl";

/** Props for the NowPlayingTile component. */
interface NowPlayingTileProps {
  track: CurrentTrack;
  isPlaying: boolean;
  onOpen: () => void;
  onPlay: () => void;
  onPause: () => void;
  onSkipNext: () => void;
  /** Spotify volume, 0–100. */
  volume: number;
  isMuted: boolean;
  onVolumeChange: (volume: number) => void;
  onMuteToggle: () => void;
}

/**
 * The wide home-screen tile for what's playing: artwork, title and artist (tap to open
 * the full player), play/pause and next, and a finger-sized volume slider.
 */
export function NowPlayingTile({
  track,
  isPlaying,
  onOpen,
  onPlay,
  onPause,
  onSkipNext,
  volume,
  isMuted,
  onVolumeChange,
  onMuteToggle,
}: NowPlayingTileProps) {
  return (
    <div className="flex items-center gap-3 rounded-2xl bg-white/[0.07] p-3 ring-1 ring-white/10">
      <button
        onClick={onOpen}
        className="flex min-w-0 flex-1 items-center gap-4 rounded-xl text-left focus:outline-none focus:ring-2 focus:ring-green-500"
        aria-label={`Open player: ${track.title} by ${track.artist}`}
      >
        {track.albumImageUrl ? (
          <img
            src={track.albumImageUrl}
            alt=""
            className="h-16 w-16 shrink-0 rounded-lg object-cover shadow-lg"
          />
        ) : (
          <div className="flex h-16 w-16 shrink-0 items-center justify-center rounded-lg bg-gray-800/60">
            <Music className="h-7 w-7 text-gray-500" aria-hidden />
          </div>
        )}
        <div className="min-w-0">
          <p className="truncate text-lg font-semibold text-white">{track.title}</p>
          <p className="truncate text-sm text-gray-400">
            {isPlaying ? track.artist : `Paused · ${track.artist}`}
          </p>
        </div>
      </button>

      <button
        onClick={isPlaying ? onPause : onPlay}
        className="shrink-0 rounded-full bg-white p-4 text-black transition-transform active:scale-95 focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label={isPlaying ? "Pause" : "Play"}
      >
        {isPlaying ? (
          <Pause className="h-6 w-6" fill="currentColor" />
        ) : (
          <Play className="h-6 w-6" fill="currentColor" />
        )}
      </button>

      <button
        onClick={onSkipNext}
        className="shrink-0 rounded-full p-4 text-gray-300 transition-transform active:scale-95 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500"
        aria-label="Next track"
      >
        <SkipForward className="h-6 w-6" fill="currentColor" />
      </button>

      <div className="shrink-0 pl-1 pr-2">
        <VolumeControl
          volume={volume}
          isMuted={isMuted}
          onVolumeChange={onVolumeChange}
          onMuteToggle={onMuteToggle}
          variant="touch"
        />
      </div>
    </div>
  );
}
