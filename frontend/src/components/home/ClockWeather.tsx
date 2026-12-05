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
import { useLongPress } from "../../hooks/useLongPress";
import { useWeather } from "../../hooks/useWeather";
import { formatClock } from "../../utils/clock";
import {
  describeWeather,
  formatTemperature,
  type WeatherIconKind,
} from "../../utils/weather";

const noop = () => {};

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
  return <Icon className="h-10 w-10 text-gray-200" strokeWidth={1.5} aria-hidden />;
}

/**
 * The current temperature with the condition centred under it, and the icon beside
 * them, for the top-right corner.
 * Absent when there is no reading to show.
 */
export function WeatherNow() {
  const weather = useWeather();
  if (!weather) return null;

  const { label, icon } = describeWeather(weather.weatherCode);

  return (
    // Icon beside the temperature; the condition centred under the temperature alone.
    <div className="grid grid-cols-[auto_auto] items-center gap-x-3 pr-5">
      <WeatherIcon kind={icon} isDay={weather.isDay} />
      {/* The degree sign hangs off the number, so the condition centres on the digits. */}
      <span className="relative justify-self-center text-5xl font-light tabular-nums text-white">
        {formatTemperature(weather.temperature).replace("°", "")}
        <span className="absolute left-full top-0">°</span>
      </span>
      <p className="col-start-2 mt-1 text-center text-base text-gray-400">{label}</p>
    </div>
  );
}

/**
 * The large centred clock with the date beneath it. A long press opens the settings,
 * so the home screen needs no gear.
 */
export function Clock({ onLongPress }: { onLongPress?: () => void }) {
  const now = useClock();
  const { time, period, date } = formatClock(now);
  const press = useLongPress(onLongPress ?? noop);

  return (
    <div className="flex select-none flex-col items-center text-center" {...(onLongPress ? press : {})}>
      {/* The digits are what's centred; AM/PM hangs off their right edge. */}
      <div className="relative">
        <span className="text-8xl font-extralight leading-none tracking-tight tabular-nums text-white">
          {time}
        </span>
        <span className="absolute bottom-0 left-full ml-2 text-2xl font-light text-gray-400">{period}</span>
      </div>
      <p className="mt-3 text-xl text-gray-400">{date}</p>
    </div>
  );
}
