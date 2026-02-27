import type {
  CurrentTrack,
  PlaybackState,
  DeviceList,
  ShuffleToggleResult,
} from "../models/playback";

const API_BASE = import.meta.env.VITE_API_BASE_URL;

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
