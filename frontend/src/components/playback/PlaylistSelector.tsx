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
        className="max-w-[220px] cursor-pointer rounded-md border border-gray-700 bg-black px-3 py-1.5 text-sm text-gray-200 outline-none transition-colors hover:border-gray-500 focus:border-green-500"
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
          className="h-20 w-20 rounded-lg border border-gray-700 object-cover shadow-lg"
        />
      ) : (
        <div className="flex h-20 w-20 items-center justify-center rounded-lg border border-gray-700 bg-gray-800 shadow-lg">
          <Music className="h-8 w-8 text-gray-600" />
        </div>
      )}
    </div>
  );
}
