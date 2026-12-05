// Models for the home screen's weather reading.

/** Current conditions, as returned by GET /api/weather. */
export interface CurrentWeather {
  /** Air temperature in {@link unit}. */
  temperature: number;
  /** WMO weather interpretation code (0 clear, 3 overcast, 61 rain, …). */
  weatherCode: number;
  /** Whether the sun is up. */
  isDay: boolean;
  /** "F" or "C". */
  unit: string;
}
