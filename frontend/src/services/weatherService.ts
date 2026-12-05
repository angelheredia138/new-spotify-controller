import type { CurrentWeather } from "../models/weather";
import { toApiError } from "./apiError";

const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/**
 * Fetches the current weather.
 * @param signal — optional abort signal.
 * @returns the reading, or null when the Pi has no location configured (204).
 */
export async function getCurrentWeather(
  signal?: AbortSignal,
): Promise<CurrentWeather | null> {
  const response = await fetch(`${API_BASE}/api/weather`, {
    credentials: "include",
    signal,
  });

  if (!response.ok) {
    throw await toApiError(response, "Weather is unavailable right now.");
  }

  if (response.status === 204) {
    return null;
  }

  return (await response.json()) as CurrentWeather;
}
