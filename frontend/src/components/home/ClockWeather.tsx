import {
  Cloud,
  CloudDrizzle,
  CloudFog,
  CloudLightning,
  CloudMoon,
  CloudRain,
  CloudSnow,
  CloudSun,
  Moon,
  Sun,
  type LucideIcon,
} from "lucide-react";
import { useClock } from "../../hooks/useClock";
import { useWeather } from "../../hooks/useWeather";
import type { CurrentWeather } from "../../models/weather";
import { formatClock } from "../../utils/clock";
import {
  describeWeather,
  formatTemperature,
  type WeatherIconKind,
} from "../../utils/weather";

/** The icons for each condition, by day and by night. */
const WEATHER_ICONS: Record<WeatherIconKind, { day: LucideIcon; night: LucideIcon }> = {
  clear: { day: Sun, night: Moon },
  "partly-cloudy": { day: CloudSun, night: CloudMoon },
  cloudy: { day: Cloud, night: Cloud },
  fog: { day: CloudFog, night: CloudFog },
  drizzle: { day: CloudDrizzle, night: CloudDrizzle },
  rain: { day: CloudRain, night: CloudRain },
  snow: { day: CloudSnow, night: CloudSnow },
  storm: { day: CloudLightning, night: CloudLightning },
};

/** The icon for a condition, with a moon instead of a sun at night. */
function WeatherIcon({ kind, isDay }: { kind: WeatherIconKind; isDay: boolean }) {
  const icons = WEATHER_ICONS[kind];
  const Icon = isDay ? icons.day : icons.night;
  return <Icon className="h-12 w-12 text-gray-200" strokeWidth={1.5} aria-hidden />;
}

/** The temperature and condition, right-aligned beside the clock. */
function WeatherReading({ weather }: { weather: CurrentWeather }) {
  const { label, icon } = describeWeather(weather.weatherCode);

  return (
    <div className="flex flex-col items-end">
      <div className="flex items-center gap-3">
        <WeatherIcon kind={icon} isDay={weather.isDay} />
        <span className="text-6xl font-light tabular-nums text-white">
          {formatTemperature(weather.temperature)}
        </span>
      </div>
      <p className="mt-1 text-lg text-gray-400">{label}</p>
    </div>
  );
}

/**
 * The top of the home screen: a large clock and the date on the left, the current
 * weather on the right. The weather is simply absent when there is none to show.
 */
export function ClockWeather() {
  const now = useClock();
  const weather = useWeather();
  const { time, period, date } = formatClock(now);

  return (
    <div className="flex items-start justify-between gap-6">
      <div>
        <div className="flex items-baseline gap-2">
          <span className="text-8xl font-extralight leading-none tracking-tight tabular-nums text-white">
            {time}
          </span>
          <span className="text-2xl font-light text-gray-400">{period}</span>
        </div>
        <p className="mt-3 text-xl text-gray-400">{date}</p>
      </div>

      {weather && <WeatherReading weather={weather} />}
    </div>
  );
}
