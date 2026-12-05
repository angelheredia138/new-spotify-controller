import type { DiscordEventMessage, DiscordState } from "../models/discord";
import { openReconnectingSocket, socketUrl } from "./reconnectingSocket";
import { toApiError } from "./apiError";

// Falls back to same-origin (empty string) when not set — used in production
// where the backend serves the frontend as static files.
const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/**
 * Sends a Discord command. Commands return 204 No Content: their effect arrives over
 * the event stream, never from the response, so a slow response cannot overwrite
 * fresher state.
 *
 * @param path — the API path, relative to the API base.
 * @param method — the HTTP method.
 * @param failureMessage — message used when the backend supplied none.
 * @param body — optional JSON body.
 */
async function command(
  path: string,
  method: "POST" | "PUT",
  failureMessage: string,
  body?: unknown,
): Promise<void> {
  const response = await fetch(`${API_BASE}${path}`, {
    method,
    credentials: "include",
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  if (!response.ok) {
    throw await toApiError(response, failureMessage);
  }
}

/** Fetches the current state. The event stream is preferred; this is a fallback. */
export async function getState(): Promise<DiscordState> {
  const response = await fetch(`${API_BASE}/api/discord/state`, {
    credentials: "include",
  });

  if (!response.ok) {
    throw await toApiError(response, "Failed to get Discord state");
  }

  return (await response.json()) as DiscordState;
}

/** Joins a call, typically the ringing one. */
export function answer(channelId: string): Promise<void> {
  return command("/api/discord/answer", "POST", "Failed to answer the call", { channelId });
}

/** Leaves the current call. */
export function leave(): Promise<void> {
  return command("/api/discord/leave", "POST", "Failed to leave the call");
}

/**
 * Stops showing a ringing call without joining it. Discord has no "decline": the PC
 * may keep ringing.
 */
export function dismissIncoming(channelId: string | null): Promise<void> {
  return command(
    "/api/discord/incoming/dismiss",
    "POST",
    "Failed to dismiss the call",
    channelId ? { channelId } : {},
  );
}

/** Mutes or unmutes the user's own microphone. */
export function setSelfMute(mute: boolean): Promise<void> {
  return command(`/api/discord/self/mute?value=${mute}`, "PUT", "Failed to change mute");
}

/** Deafens or undeafens the user. */
export function setSelfDeafen(deaf: boolean): Promise<void> {
  return command(`/api/discord/self/deafen?value=${deaf}`, "PUT", "Failed to change deafen");
}

/** Sets how loud the user hears one participant (0–200; clamped by the backend). */
export function setUserVolume(userId: string, volume: number): Promise<void> {
  return command(
    `/api/discord/participants/${encodeURIComponent(userId)}/volume?value=${Math.round(volume)}`,
    "PUT",
    "Failed to change their volume",
  );
}

/** Locally mutes or unmutes one participant. */
export function setUserMute(userId: string, mute: boolean): Promise<void> {
  return command(
    `/api/discord/participants/${encodeURIComponent(userId)}/mute?value=${mute}`,
    "PUT",
    "Failed to change their mute",
  );
}

/** Callbacks for {@link connectEvents}. */
export interface DiscordEventHandlers {
  /** A state push arrived. */
  onState: (state: DiscordState) => void;
  /** The socket opened (true) or closed (false). */
  onConnectionChange: (connected: boolean) => void;
}

/**
 * Opens the Discord event stream and keeps it open, reconnecting after every close.
 *
 * @returns a function that closes the stream and stops reconnecting.
 */
export function connectEvents(handlers: DiscordEventHandlers): () => void {
  return openReconnectingSocket<DiscordEventMessage>(socketUrl("/api/discord/events"), {
    onMessage: (message) => {
      if (message.type === "state") {
        handlers.onState(message.state);
      }
    },
    onConnectionChange: handlers.onConnectionChange,
  });
}
