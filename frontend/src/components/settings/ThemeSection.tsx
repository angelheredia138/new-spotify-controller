import { Check } from "lucide-react";
import { useSettings } from "../../context/SettingsContext";
import { AMBIENT_CHOICES, THEMES } from "../../utils/themes";
import { Toggle } from "./Toggle";

/** Theme presets as swatches, the album tint switch, and the ambient mode delay. */
export function ThemeSection() {
  const { settings, update } = useSettings();

  return (
    <div className="flex flex-col gap-5">
      <div className="grid grid-cols-4 gap-3">
        {THEMES.map((theme) => {
          const selected = settings.theme === theme.id;
          return (
            <button
              key={theme.id}
              onClick={() => void update({ ...settings, theme: theme.id })}
              aria-pressed={selected}
              className={`relative flex h-24 flex-col justify-end overflow-hidden rounded-2xl p-3 text-left ring-2 transition-transform active:scale-[0.97] focus:outline-none ${
                selected ? "ring-white" : "ring-white/10"
              }`}
              style={{ background: `radial-gradient(ellipse at top, ${theme.glow} 0%, #000 90%)` }}
            >
              <span
                className="absolute right-3 top-3 flex h-6 w-6 items-center justify-center rounded-full"
                style={{ backgroundColor: theme.accent }}
              >
                {selected && <Check className="h-4 w-4 text-black" strokeWidth={3} aria-hidden />}
              </span>
              <span className="text-sm font-semibold text-white">{theme.name}</span>
            </button>
          );
        })}
      </div>

      <div className="flex items-center justify-between gap-4 rounded-2xl bg-white/[0.07] p-4 ring-1 ring-white/10">
        <div>
          <p className="font-semibold text-white">Tint from album art</p>
          <p className="text-sm text-gray-400">While something plays, the glow takes the cover's colour.</p>
        </div>
        <Toggle
          checked={settings.albumTint}
          onChange={(albumTint) => void update({ ...settings, albumTint })}
          label="Tint from album art"
        />
      </div>

      <div className="flex items-center justify-between gap-4 rounded-2xl bg-white/[0.07] p-4 ring-1 ring-white/10">
        <div className="min-w-0">
          <p className="font-semibold text-white">Ambient mode</p>
          <p className="text-sm text-gray-400">After this long without a touch: the cover, or a big clock.</p>
        </div>
        <div className="flex shrink-0 gap-1 rounded-full bg-black/30 p-1" role="radiogroup" aria-label="Ambient mode delay">
          {AMBIENT_CHOICES.map((minutes) => {
            const selected = (settings.ambientMinutes ?? 2) === minutes;
            return (
              <button
                key={minutes}
                role="radio"
                aria-checked={selected}
                onClick={() => void update({ ...settings, ambientMinutes: minutes })}
                className={`h-10 min-w-11 rounded-full px-3 text-sm font-semibold transition-colors focus:outline-none focus:ring-2 focus:ring-accent ${
                  selected ? "bg-accent text-black" : "text-gray-300"
                }`}
              >
                {minutes === 0 ? "Off" : `${minutes}m`}
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}
