import {
  Play,
  Pause,
  SkipForward,
  SkipBack,
  Shuffle,
  RotateCcw,
} from "lucide-react";

/** Props for the PlaybackControls component. */
interface PlaybackControlsProps {
  isPlaying: boolean;
  shuffleState: boolean;
  onPlay: () => void;
  onPause: () => void;
  onSkipNext: () => void;
  onSkipPrevious: () => void;
  onToggleShuffle: () => void;
  onRestart: () => void;
}

/**
 * Renders the five main playback control buttons:
 * [Shuffle] [Previous] [Play/Pause] [Next] [Restart]
 *
 * Play/Pause is larger and highlighted. Shuffle shows active state with green.
 */
export function PlaybackControls({
  isPlaying,
  shuffleState,
  onPlay,
  onPause,
  onSkipNext,
  onSkipPrevious,
  onToggleShuffle,
  onRestart,
}: PlaybackControlsProps) {
  return (
    <div className="flex items-center gap-4 sm:gap-6">
      {/* Shuffle */}
      <button
        onClick={onToggleShuffle}
        className={`rounded-full p-2 transition-transform hover:scale-105 focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black ${
          shuffleState ? "text-spotify-green" : "text-gray-300 hover:text-white"
        }`}
        aria-label={shuffleState ? "Disable shuffle" : "Enable shuffle"}
      >
        <Shuffle className="h-5 w-5" />
      </button>

      {/* Previous */}
      <button
        onClick={onSkipPrevious}
        className="rounded-full p-2 text-gray-300 transition-transform hover:scale-105 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label="Previous track"
      >
        <SkipBack className="h-5 w-5" fill="currentColor" />
      </button>

      {/* Play / Pause */}
      <button
        onClick={isPlaying ? onPause : onPlay}
        className="rounded-full bg-white p-4 text-black transition-transform hover:scale-105 focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label={isPlaying ? "Pause" : "Play"}
      >
        {isPlaying ? (
          <Pause className="h-6 w-6" fill="currentColor" />
        ) : (
          <Play className="h-6 w-6" fill="currentColor" />
        )}
      </button>

      {/* Next */}
      <button
        onClick={onSkipNext}
        className="rounded-full p-2 text-gray-300 transition-transform hover:scale-105 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label="Next track"
      >
        <SkipForward className="h-5 w-5" fill="currentColor" />
      </button>

      {/* Restart */}
      <button
        onClick={onRestart}
        className="rounded-full p-2 text-gray-300 transition-transform hover:scale-105 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label="Restart track"
      >
        <RotateCcw className="h-5 w-5" />
      </button>
    </div>
  );
}
