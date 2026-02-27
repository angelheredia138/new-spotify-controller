import { useEffect, useCallback } from "react";
import { usePlayback } from "../../hooks/usePlayback";
import { Music } from "lucide-react";

/**
 * Truncates a playlist name to a maximum length, appending "..." if truncated.
 */
function truncateName(name: string, maxLength = 30): string {
  return name.length > maxLength ? name.slice(0, maxLength) + "..." : name;
}

/**
 * Playlist dropdown selector with cover image.
 * Displays the user's playlists, auto-selects the active one,
 * and handles playlist switching with fast-polling.
 */
export function PlaylistSelector() {
  const {
    playlists,
    selectedPlaylistId,
    playlistImageUrl,
    fetchPlaylists,
    changePlaylist,
  } = usePlayback();

  // Fetch playlists on mount
  useEffect(() => {
    fetchPlaylists();
  }, [fetchPlaylists]);

  // If the active playlist isn't in the user's list, add it as "Unknown Playlist"
  const displayPlaylists = (() => {
    if (
      selectedPlaylistId &&
      playlists.length > 0 &&
      !playlists.some((p) => p.id === selectedPlaylistId)
    ) {
      return [
        ...playlists,
        { id: selectedPlaylistId, name: "Unknown Playlist", imageUrl: null },
      ];
    }
    return playlists;
  })();

  const handleChange = useCallback(
    async (e: React.ChangeEvent<HTMLSelectElement>) => {
      const playlistId = e.target.value;
      if (playlistId && playlistId !== selectedPlaylistId) {
        await changePlaylist(playlistId);
      }
    },
    [selectedPlaylistId, changePlaylist],
  );

  return (
    <div className="flex flex-col items-end gap-2">
      {/* Playlist dropdown */}
      <select
        value={selectedPlaylistId ?? ""}
        onChange={(e) => void handleChange(e)}
        className="max-w-[180px] cursor-pointer rounded-md border border-gray-700 bg-black/80 px-2 py-1.5 text-xs text-gray-200 outline-none backdrop-blur-sm transition-colors hover:border-gray-500 focus:border-green-500 focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black sm:max-w-[220px] sm:px-3 sm:text-sm"
        aria-label="Select playlist"
      >
        {playlists.length === 0 && !selectedPlaylistId && (
          <option value="" disabled>
            No playlists
          </option>
        )}
        {!selectedPlaylistId && playlists.length > 0 && (
          <option value="" disabled>
            Select a playlist
          </option>
        )}
        {displayPlaylists.map((playlist) => (
          <option key={playlist.id} value={playlist.id}>
            {truncateName(playlist.name)}
          </option>
        ))}
      </select>

      {/* Playlist cover image */}
      {playlistImageUrl ? (
        <img
          src={playlistImageUrl}
          alt="Playlist cover"
          className="h-14 w-14 rounded-lg border border-gray-700 object-cover shadow-lg sm:h-20 sm:w-20"
        />
      ) : (
        <div className="flex h-14 w-14 items-center justify-center rounded-lg border border-gray-700 bg-gray-800/60 shadow-lg sm:h-20 sm:w-20">
          <Music className="h-6 w-6 text-gray-600 sm:h-8 sm:w-8" />
        </div>
      )}
    </div>
  );
}
