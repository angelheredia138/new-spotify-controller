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
      <div className="flex items-center gap-4">
        <div className="flex h-32 w-32 items-center justify-center rounded-lg bg-gray-800 shadow-lg">
          <Music className="h-12 w-12 text-gray-600" />
        </div>
        <div>
          <p className="text-lg font-bold text-gray-500">No track playing</p>
          <p className="text-sm text-gray-600">
            Play something on Spotify to get started
          </p>
        </div>
      </div>
    );
  }

  return (
    <div className="flex items-center gap-4">
      {currentTrack.albumImageUrl ? (
        <img
          src={currentTrack.albumImageUrl}
          alt={`${currentTrack.title} album art`}
          className="h-32 w-32 rounded-lg object-cover shadow-lg"
        />
      ) : (
        <div className="flex h-32 w-32 items-center justify-center rounded-lg bg-gray-800 shadow-lg">
          <Music className="h-12 w-12 text-gray-600" />
        </div>
      )}
      <div className="min-w-0">
        <p className="truncate text-lg font-bold text-white">
          {currentTrack.title}
        </p>
        <p className="truncate text-sm text-gray-300">
          {currentTrack.artist}
        </p>
      </div>
    </div>
  );
}
