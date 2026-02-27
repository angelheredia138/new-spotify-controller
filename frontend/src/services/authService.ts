import type {
  LoginUrlResponse,
  SessionInfo,
  SpotifyUserProfile,
} from "../models/auth";

// Falls back to same-origin when not set — used in production
// where the backend serves the frontend as static files.
const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/**
 * Fetches the Spotify authorization URL from the backend.
 */
export async function getLoginUrl(): Promise<LoginUrlResponse> {
  const response = await fetch(`${API_BASE}/api/auth/login-url`, {
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Failed to get login URL");
  }

  return response.json();
}

/**
 * Sends the authorization code to the backend to exchange for tokens.
 * The backend sets an httpOnly cookie with the session ID.
 * The state parameter is passed as a query param for CSRF validation.
 */
export async function handleCallback(
  code: string,
  state: string,
): Promise<SessionInfo> {
  const base = API_BASE || window.location.origin;
  const url = new URL(`${base}/api/auth/callback`);
  url.searchParams.set("state", state);

  const response = await fetch(url.toString(), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ code }),
  });

  if (!response.ok) {
    const errorData = await response.json().catch(() => null);
    throw new Error(errorData?.error || "Failed to authenticate with Spotify");
  }

  return response.json();
}

/**
 * Fetches the current user's Spotify profile.
 * Returns the profile if authenticated, throws if not.
 */
export async function getMe(): Promise<SpotifyUserProfile> {
  const response = await fetch(`${API_BASE}/api/auth/me`, {
    credentials: "include",
  });

  if (!response.ok) {
    throw new Error("Not authenticated");
  }

  return response.json();
}

/**
 * Logs the user out by clearing the backend session.
 */
export async function logout(): Promise<void> {
  await fetch(`${API_BASE}/api/auth/logout`, {
    method: "POST",
    credentials: "include",
  });
}
