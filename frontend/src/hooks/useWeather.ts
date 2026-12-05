import { useEffect, useState } from "react";
import type { CurrentWeather } from "../models/weather";
import { getCurrentWeather } from "../services/weatherService";

/** How often to ask for a fresh reading. The backend caches for the same period. */
const REFRESH_INTERVAL_MS = 10 * 60 * 1_000;

/** How long a reading may be shown after refreshes start failing. */
const MAX_READING_AGE_MS = 60 * 60 * 1_000;

/**
 * The current weather, refreshed every ten minutes.
 *
 * Weather is decorative: a failed refresh keeps showing the last reading for up to an
 * hour rather than flashing an error, and after that the reading simply disappears.
 *
 * @returns the reading, or null when there is none to show.
 */
export function useWeather(): CurrentWeather | null {
  const [reading, setReading] = useState<{ weather: CurrentWeather; at: number } | null>(
    null,
  );

  useEffect(() => {
    let controller: AbortController | null = null;

    const refresh = async () => {
      controller?.abort();
      controller = new AbortController();
      try {
        const weather = await getCurrentWeather(controller.signal);
        setReading(weather ? { weather, at: Date.now() } : null);
      } catch {
        if (controller.signal.aborted) return;
        setReading((previous) =>
          previous && Date.now() - previous.at < MAX_READING_AGE_MS ? previous : null,
        );
      }
    };

    void refresh();
    const id = setInterval(() => void refresh(), REFRESH_INTERVAL_MS);
    return () => {
      clearInterval(id);
      controller?.abort();
    };
  }, []);

  return reading?.weather ?? null;
}
