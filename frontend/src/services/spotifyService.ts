import type {
  CurrentTrack,
  PlaybackState,
  PlaybackSnapshot,
  DeviceList,
  ShuffleToggleResult,
  PlaylistSummary,
} from "../models/playback";
import { toApiError } from "./apiError";

// Falls back to same-origin (empty string) when not set — used in production
// where the backend serves the frontend as static files.
const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/** Options for a backend request. */
interface RequestOptions {
  method?: string;
  signal?: AbortSignal;
  body?: unknown;
}

/**
 * Sends a request to the backend, throwing a typed {@link ApiError} on failure.
 *
 * @param path — the API path, relative to the API base.
 * @param failureMessage — message used when the backend supplied none.
 * @param options — method, abort signal and JSON body.
 * @returns the parsed response, or null for a 204 No Content.
 */
async function request<T>(
  path: string,
  failureMessage: string,
  options: RequestOptions = {},
): Promise<T | null> {
  const response = await fetch(`${API_BASE}${path}`, {
    method: options.method ?? "GET",
    credentials: "include",
    signal: options.signal,
    headers: options.body === undefined ? undefined : { "Content-Type": "application/json" },
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
  });

  if (!response.ok) {
    throw await toApiError(response, failureMessage);
  }

  if (response.status === 204) {
    return null;
  }

  return (await response.json()) as T;
}

/**
 * Fetches playback state and the currently playing track in one call.
 * This is what the app polls — one backend request, one Spotify request.
 * @param signal — optional abort signal so a superseded sync can be cancelled.
 */
export async function getSnapshot(
  signal?: AbortSignal,
): Promise<PlaybackSnapshot> {
  const snapshot = await request<PlaybackSnapshot>(
    "/api/playback/snapshot",
    "Failed to get playback snapshot",
    { signal },
  );

  return snapshot ?? { state: null, track: null };
}

/**
 * Fetches the full playback state from the backend.
 * Returns null when nothing is playing (204 No Content).
 * @param signal — optional abort signal so a superseded sync can be cancelled.
 */
export function getPlaybackState(
  signal?: AbortSignal,
): Promise<PlaybackState | null> {
  return request<PlaybackState>(
    "/api/playback/state",
    "Failed to get playback state",
    { signal },
  );
}

/**
 * Fetches the currently playing track with metadata.
 * Returns null when nothing is playing (204 No Content).
 * @param signal — optional abort signal so a superseded sync can be cancelled.
 */
export function getCurrentlyPlaying(
  signal?: AbortSignal,
): Promise<CurrentTrack | null> {
  return request<CurrentTrack>(
    "/api/playback/currently-playing",
    "Failed to get currently playing track",
    { signal },
  );
}

/**
 * Resumes playback on the active device.
 */
export async function play(): Promise<void> {
  await request("/api/playback/play", "Failed to resume playback", {
    method: "PUT",
  });
}

/**
 * Pauses playback on the active device.
 */
export async function pause(): Promise<void> {
  await request("/api/playback/pause", "Failed to pause playback", {
    method: "PUT",
  });
}

/**
 * Skips to the next track.
 */
export async function skipNext(): Promise<void> {
  await request("/api/playback/next", "Failed to skip to next track", {
    method: "POST",
  });
}

/**
 * Skips to the previous track.
 */
export async function skipPrevious(): Promise<void> {
  await request("/api/playback/previous", "Failed to skip to previous track", {
    method: "POST",
  });
}

/**
 * Toggles shuffle mode on/off.
 * Returns the new shuffle state.
 */
export async function toggleShuffle(): Promise<ShuffleToggleResult> {
  const result = await request<ShuffleToggleResult>(
    "/api/playback/shuffle",
    "Failed to toggle shuffle",
    { method: "PUT" },
  );

  return result ?? { newShuffleState: false };
}

/**
 * Restarts the current track (seeks to beginning).
 */
export async function restart(): Promise<void> {
  await request("/api/playback/restart", "Failed to restart track", {
    method: "PUT",
  });
}

/**
 * Seeks to a specific position in the current track.
 * @param positionMs — position in milliseconds to seek to.
 */
export async function seek(positionMs: number): Promise<void> {
  await request(
    `/api/playback/seek?positionMs=${Math.round(positionMs)}`,
    "Failed to seek",
    { method: "PUT" },
  );
}

/**
 * Sets the playback volume on the active device.
 * @param volumePercent — volume level, 0–100.
 */
export async function setVolume(volumePercent: number): Promise<void> {
  await request(
    `/api/playback/volume?volumePercent=${Math.round(volumePercent)}`,
    "Failed to set volume",
    { method: "PUT" },
  );
}

/**
 * Fetches available Spotify Connect devices.
 */
export async function getDevices(): Promise<DeviceList> {
  const devices = await request<DeviceList>(
    "/api/playback/devices",
    "Failed to get devices",
  );

  return devices ?? { devices: [] };
}

/**
 * Moves playback to a specific Spotify Connect device.
 * @param deviceId — the target device ID.
 * @param play — whether playback should start on the target device.
 */
export async function transferPlayback(
  deviceId: string,
  play = true,
): Promise<void> {
  await request("/api/playback/transfer", "Failed to transfer playback", {
    method: "PUT",
    body: { deviceId, play },
  });
}

/**
 * Fetches the current user's playlists from the backend.
 */
export async function getPlaylists(): Promise<PlaylistSummary[]> {
  const data = await request<{ playlists: PlaylistSummary[] }>(
    "/api/playlists",
    "Failed to get playlists",
  );

  return data?.playlists ?? [];
}

/**
 * Fetches the cover image URL for a specific playlist.
 * Returns null if no image is available (204 No Content).
 * @param playlistId — the Spotify playlist ID.
 * @param signal — optional abort signal so a superseded sync can be cancelled.
 */
export async function getPlaylistImage(
  playlistId: string,
  signal?: AbortSignal,
): Promise<string | null> {
  const data = await request<{ imageUrl: string }>(
    `/api/playlists/${playlistId}/image`,
    "Failed to get playlist image",
    { signal },
  );

  return data?.imageUrl ?? null;
}

/**
 * Changes playback to a specific playlist.
 * @param playlistId — the Spotify playlist ID.
 */
export async function changePlaylist(playlistId: string): Promise<void> {
  await request("/api/playback/playlist", "Failed to change playlist", {
    method: "PUT",
    body: { playlistId },
  });
}
