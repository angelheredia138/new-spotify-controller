import { useEffect, useState } from "react";
import { Check, ChevronDown, Music, X } from "lucide-react";
import { usePlayback } from "../../hooks/usePlayback";
import type { PlaylistSummary } from "../../models/playback";

/** A playlist's cover, or a music note when it has none. */
function PlaylistCover({ url, sizeClassName }: { url: string | null; sizeClassName: string }) {
  return url ? (
    <img src={url} alt="" className={`${sizeClassName} shrink-0 rounded-lg object-cover`} draggable={false} />
  ) : (
    <div className={`${sizeClassName} flex shrink-0 items-center justify-center rounded-lg bg-gray-800`}>
      <Music className="h-1/2 w-1/2 text-gray-500" aria-hidden />
    </div>
  );
}

/**
 * The playlist picker on the player: the current playlist's cover and name as a
 * finger-sized button, opening a sheet that lists every playlist in big rows to scroll
 * and tap. (A native dropdown was too small and fiddly for a finger.)
 */
export function PlaylistSelector() {
  const { playlists, selectedPlaylistId, playlistImageUrl, fetchPlaylists, changePlaylist } = usePlayback();
  const [open, setOpen] = useState(false);

  useEffect(() => {
    fetchPlaylists();
  }, [fetchPlaylists]);

  // The active playlist may not be one of the user's own (someone else's, or a mix).
  const displayPlaylists: PlaylistSummary[] =
    selectedPlaylistId && playlists.length > 0 && !playlists.some((p) => p.id === selectedPlaylistId)
      ? [...playlists, { id: selectedPlaylistId, name: "Unknown playlist", imageUrl: null }]
      : playlists;

  const current = displayPlaylists.find((p) => p.id === selectedPlaylistId) ?? null;

  const choose = (id: string) => {
    setOpen(false);
    if (id !== selectedPlaylistId) {
      void changePlaylist(id);
    }
  };

  return (
    <>
      <button
        onClick={() => setOpen(true)}
        className="flex max-w-[220px] items-center gap-3 rounded-xl bg-black/60 p-2 pr-3 ring-1 ring-white/10 backdrop-blur-sm transition-transform active:scale-[0.97] focus:outline-none focus:ring-2 focus:ring-accent"
        aria-label="Choose a playlist"
      >
        <PlaylistCover url={playlistImageUrl ?? current?.imageUrl ?? null} sizeClassName="h-12 w-12" />
        <span className="min-w-0 flex-1 truncate text-left text-sm font-semibold text-white">
          {current?.name ?? (playlists.length > 0 ? "Choose a playlist" : "No playlists")}
        </span>
        <ChevronDown className="h-4 w-4 shrink-0 text-gray-400" aria-hidden />
      </button>

      {open && (
        <div
          className="fixed inset-0 z-40 flex items-center justify-center bg-black/70 p-6"
          onClick={() => setOpen(false)}
          role="dialog"
          aria-modal="true"
          aria-label="Playlists"
        >
          <div
            className="flex max-h-full w-full max-w-lg flex-col rounded-2xl bg-gray-900 ring-1 ring-white/10"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between p-4 pb-2">
              <h2 className="text-lg font-semibold text-white">Playlists</h2>
              <button
                onClick={() => setOpen(false)}
                className="rounded-full p-3 text-gray-400 hover:text-white focus:outline-none focus:ring-2 focus:ring-accent"
                aria-label="Close"
              >
                <X className="h-6 w-6" />
              </button>
            </div>

            <ul className="min-h-0 overflow-y-auto overscroll-contain px-2 pb-2">
              {displayPlaylists.map((playlist) => {
                const selected = playlist.id === selectedPlaylistId;
                return (
                  <li key={playlist.id}>
                    <button
                      onClick={() => choose(playlist.id)}
                      className={`flex h-16 w-full items-center gap-3 rounded-xl px-2 text-left focus:outline-none focus:ring-2 focus:ring-accent ${
                        selected ? "bg-accent/15" : "active:bg-white/10"
                      }`}
                    >
                      <PlaylistCover url={playlist.imageUrl} sizeClassName="h-12 w-12" />
                      <span className="min-w-0 flex-1 truncate font-semibold text-white">{playlist.name}</span>
                      {selected && <Check className="h-5 w-5 shrink-0 text-accent-light" aria-label="Playing" />}
                    </button>
                  </li>
                );
              })}
              {displayPlaylists.length === 0 && <li className="p-4 text-sm text-gray-400">No playlists.</li>}
            </ul>
          </div>
        </div>
      )}
    </>
  );
}
