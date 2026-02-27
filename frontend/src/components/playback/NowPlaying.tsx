import type { CurrentTrack } from "../../models/playback";
import { Music } from "lucide-react";

/** Props for the NowPlaying component. */
interface NowPlayingProps {
  currentTrack: CurrentTrack | null;
}

/**
 * Displays the currently playing track: album artwork, song title, and artist name.
 * Shows a placeholder when no track is playing.
 */
export function NowPlaying({ currentTrack }: NowPlayingProps) {
  if (!currentTrack) {
    return (
      <div className="flex items-center gap-3 sm:gap-4">
        <div className="flex h-20 w-20 shrink-0 items-center justify-center rounded-lg bg-gray-800/60 shadow-lg sm:h-32 sm:w-32">
          <Music className="h-8 w-8 text-gray-600 sm:h-12 sm:w-12" />
        </div>
        <div className="min-w-0">
          <p className="truncate text-base font-bold text-gray-500 sm:text-lg">
            No track playing
          </p>
          <p className="truncate text-xs text-gray-600 sm:text-sm">
            Play something on Spotify to get started
          </p>
        </div>
      </div>
    );
  }

  return (
    <div className="flex items-center gap-3 sm:gap-4">
      {currentTrack.albumImageUrl ? (
        <img
          src={currentTrack.albumImageUrl}
          alt={`${currentTrack.title} album art`}
          className="h-20 w-20 shrink-0 rounded-lg object-cover shadow-lg sm:h-32 sm:w-32"
        />
      ) : (
        <div className="flex h-20 w-20 shrink-0 items-center justify-center rounded-lg bg-gray-800/60 shadow-lg sm:h-32 sm:w-32">
          <Music className="h-8 w-8 text-gray-600 sm:h-12 sm:w-12" />
        </div>
      )}
      <div className="min-w-0">
        <p className="truncate text-base font-bold text-white sm:text-lg">
          {currentTrack.title}
        </p>
        <p className="truncate text-xs text-gray-300 sm:text-sm">
          {currentTrack.artist}
        </p>
      </div>
    </div>
  );
}
