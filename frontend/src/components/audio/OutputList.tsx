import { Check, Headphones, Loader2, Speaker } from "lucide-react";
import type { PcAudioOutput } from "../../models/pc";
import { outputName } from "../../context/pcReducer";

/** The icon for an output: headphones for anything that says so, a speaker otherwise. */
// eslint-disable-next-line react-refresh/only-export-components
export function outputIcon(output: PcAudioOutput | null) {
  const text = `${output?.label ?? ""} ${output?.name ?? ""}`;
  return /head(phone|set)/i.test(text) ? Headphones : Speaker;
}

/** Props for the OutputList component. */
interface OutputListProps {
  outputs: PcAudioOutput[];
  /** The output being switched to, until the PC confirms. */
  switchingTo: string | null;
  /** Whether outputs can be switched right now. */
  isLive: boolean;
  onSelect: (deviceId: string) => void;
}

/**
 * Every output on the PC as a big button; tap one to make it the default. The
 * labelled ones (the home tile's pair) come first.
 */
export function OutputList({ outputs, switchingTo, isLive, onSelect }: OutputListProps) {
  if (outputs.length === 0) {
    return <p className="text-sm text-gray-400">No outputs on the PC.</p>;
  }

  return (
    <ul className="flex flex-col gap-2">
      {outputs.map((output) => {
        const Icon = outputIcon(output);
        const isSwitching = switchingTo === output.id;
        const short = outputName(output);

        return (
          <li key={output.id}>
            <button
              onClick={() => onSelect(output.id)}
              disabled={!isLive || output.isDefault || switchingTo !== null}
              className={`flex h-14 w-full items-center gap-3 rounded-xl px-4 text-left ring-1 transition-transform active:scale-[0.98] focus:outline-none focus:ring-2 focus:ring-green-500 disabled:active:scale-100 ${
                output.isDefault ? "bg-green-500/15 ring-green-500/40" : "bg-white/[0.07] ring-white/10 disabled:opacity-50"
              }`}
              aria-pressed={output.isDefault}
            >
              <Icon className={`h-6 w-6 shrink-0 ${output.isDefault ? "text-green-400" : "text-gray-300"}`} aria-hidden />
              <div className="min-w-0 flex-1">
                <p className="truncate font-semibold text-white">{short}</p>
                {short !== output.name && <p className="truncate text-xs text-gray-400">{output.name}</p>}
              </div>
              {isSwitching && <Loader2 className="h-5 w-5 shrink-0 animate-spin text-gray-300" aria-label="Switching" />}
              {output.isDefault && <Check className="h-5 w-5 shrink-0 text-green-400" aria-label="Current output" />}
            </button>
          </li>
        );
      })}
    </ul>
  );
}
