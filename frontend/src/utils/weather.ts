/** Which icon family a condition is drawn with. */
export type WeatherIconKind =
  | "clear"
  | "partly-cloudy"
  | "cloudy"
  | "fog"
  | "drizzle"
  | "rain"
  | "snow"
  | "storm";

/** A short, human description of a WMO weather code. */
export interface WeatherDescription {
  label: string;
  icon: WeatherIconKind;
}

/**
 * Describes a WMO weather interpretation code, the scheme Open-Meteo reports in.
 * Unknown codes fall back to a neutral "Cloudy" rather than showing a number.
 *
 * @see https://open-meteo.com/en/docs (WMO Weather interpretation codes)
 */
export function describeWeather(code: number): WeatherDescription {
  switch (code) {
    case 0:
      return { label: "Clear", icon: "clear" };
    case 1:
      return { label: "Mostly clear", icon: "clear" };
    case 2:
      return { label: "Partly cloudy", icon: "partly-cloudy" };
    case 3:
      return { label: "Overcast", icon: "cloudy" };
    case 45:
    case 48:
      return { label: "Fog", icon: "fog" };
    case 51:
    case 53:
    case 55:
      return { label: "Drizzle", icon: "drizzle" };
    case 56:
    case 57:
      return { label: "Freezing drizzle", icon: "drizzle" };
    case 61:
    case 63:
      return { label: "Rain", icon: "rain" };
    case 65:
      return { label: "Heavy rain", icon: "rain" };
    case 66:
    case 67:
      return { label: "Freezing rain", icon: "rain" };
    case 71:
    case 73:
    case 75:
    case 77:
      return { label: "Snow", icon: "snow" };
    case 80:
    case 81:
    case 82:
      return { label: "Showers", icon: "rain" };
    case 85:
    case 86:
      return { label: "Snow showers", icon: "snow" };
    case 95:
      return { label: "Thunderstorm", icon: "storm" };
    case 96:
    case 99:
      return { label: "Thunderstorm, hail", icon: "storm" };
    default:
      return { label: "Cloudy", icon: "cloudy" };
  }
}

/** Formats a temperature as a whole number of degrees, e.g. "64°". */
export function formatTemperature(temperature: number): string {
  // Math.round(-0.4) is -0, which would print as "-0°".
  const rounded = Math.round(temperature) || 0;
  return `${rounded}°`;
}
