import type {
  CurrentTrack,
  PlaybackState,
  DeviceList,
  ShuffleToggleResult,
  PlaylistSummary,
} from "../models/playback";

// Falls back to same-origin (empty string) when not set — used in production
// where the backend serves the frontend as static files.
const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/**
 * Fetches the full playback state from the backend.
 * Returns null when nothing is playing (204 No Content).
 */
export async function getPlaybackState(): Promise<PlaybackState | null> {
  const response = await fetch(`${API_BASE}/api/playback/state`, {
    credentials: "include",
  });

  if (response.status === 204) return null;

  if (!response.ok) {
    throw new Error("Failed to get playback state");
  }

  return response.json();
}

/**
 * Fetches the currently playing track with metadata.
 * Returns null when nothing is playing (204 No Content).
 */
export async function getCurrentlyPlaying(): Promise<CurrentTrack | null> {
  const response = await fetch(`${API_BASE}/api/playback/currently-playing`, {
    credentials: "include",
  });

  if (response.status === 204) return null;

  if (!response.ok) {
    throw new Error("Failed to get currently playing track");
  }

  return response.json();
}

/**
 * Resumes playback on the active device.
 */
export async function play(): Promise<void> {
  const response = await fetch(`${API_BASE}/api/playback/play`, {
    method: "PUT",
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to resume playback");
  }
}

/**
 * Pauses playback on the active device.
 */
export async function pause(): Promise<void> {
  const response = await fetch(`${API_BASE}/api/playback/pause`, {
    method: "PUT",
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to pause playback");
  }
}

/**
 * Skips to the next track.
 */
export async function skipNext(): Promise<void> {
  const response = await fetch(`${API_BASE}/api/playback/next`, {
    method: "POST",
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to skip to next track");
  }
}

/**
 * Skips to the previous track.
 */
export async function skipPrevious(): Promise<void> {
  const response = await fetch(`${API_BASE}/api/playback/previous`, {
    method: "POST",
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to skip to previous track");
  }
}

/**
 * Toggles shuffle mode on/off.
 * Returns the new shuffle state.
 */
export async function toggleShuffle(): Promise<ShuffleToggleResult> {
  const response = await fetch(`${API_BASE}/api/playback/shuffle`, {
    method: "PUT",
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to toggle shuffle");
  }

  return response.json();
}

/**
 * Restarts the current track (seeks to beginning).
 */
export async function restart(): Promise<void> {
  const response = await fetch(`${API_BASE}/api/playback/restart`, {
    method: "PUT",
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to restart track");
  }
}

/**
 * Seeks to a specific position in the current track.
 * @param positionMs — position in milliseconds to seek to.
 */
export async function seek(positionMs: number): Promise<void> {
  const response = await fetch(
    `${API_BASE}/api/playback/seek?positionMs=${Math.round(positionMs)}`,
    {
      method: "PUT",
      credentials: "include",
    },
  );

  if (!response.ok) {
    throw new Error("Failed to seek");
  }
}

/**
 * Sets the playback volume on the active device.
 * @param volumePercent — volume level, 0–100.
 */
export async function setVolume(volumePercent: number): Promise<void> {
  const response = await fetch(
    `${API_BASE}/api/playback/volume?volumePercent=${Math.round(volumePercent)}`,
    {
      method: "PUT",
      credentials: "include",
    },
  );

  if (!response.ok) {
    throw new Error("Failed to set volume");
  }
}

/**
 * Fetches available Spotify Connect devices.
 */
export async function getDevices(): Promise<DeviceList> {
  const response = await fetch(`${API_BASE}/api/playback/devices`, {
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to get devices");
  }

  return response.json();
}

/**
 * Fetches the current user's playlists from the backend.
 */
export async function getPlaylists(): Promise<PlaylistSummary[]> {
  const response = await fetch(`${API_BASE}/api/playlists`, {
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to get playlists");
  }

  const data: { playlists: PlaylistSummary[] } = await response.json();
  return data.playlists;
}

/**
 * Fetches the cover image URL for a specific playlist.
 * Returns null if no image is available (204 No Content).
 */
export async function getPlaylistImage(
  playlistId: string,
): Promise<string | null> {
  const response = await fetch(
    `${API_BASE}/api/playlists/${playlistId}/image`,
    { credentials: "include" },
  );

  if (response.status === 204) return null;

  if (!response.ok) {
    throw new Error("Failed to get playlist image");
  }

  const data: { imageUrl: string } = await response.json();
  return data.imageUrl;
}

/**
 * Changes playback to a specific playlist.
 * @param playlistId — the Spotify playlist ID.
 */
export async function changePlaylist(playlistId: string): Promise<void> {
  const response = await fetch(`${API_BASE}/api/playback/playlist`, {
    method: "PUT",
    credentials: "include",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ playlistId }),
  });

  if (!response.ok) {
    throw new Error("Failed to change playlist");
  }
}
