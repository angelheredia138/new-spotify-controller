import { Lock, Moon, Power, RotateCcw, X } from "lucide-react";
import { usePc } from "../../hooks/usePc";
import { powerTile } from "../../context/pcReducer";
import { HoldButton } from "./HoldButton";

/** Props for the PowerSheet component. */
interface PowerSheetProps {
  onClose: () => void;
  /** Goodnight was accepted: the hub is about to go dark. */
  onGoodnight: () => void;
}

/**
 * The power panel, over the home screen. Lock is a tap; Restart, Shut down and
 * Goodnight must be held, so a stray tap can never turn anything off. While the PC is
 * off it offers "Turn on PC" instead.
 */
export function PowerSheet({ onClose, onGoodnight }: PowerSheetProps) {
  const pc = usePc();
  const tile = powerTile(pc);

  const run = (action: () => Promise<void>) => {
    onClose();
    void action();
  };

  const goodnight = async () => {
    if (await pc.goodnight()) {
      onGoodnight();
    }
  };

  return (
    <div
      className="absolute inset-0 z-40 flex items-end justify-center bg-black/70 p-6"
      onClick={onClose}
      role="dialog"
      aria-modal="true"
      aria-label="Power"
    >
      <div
        className="w-full max-w-xl rounded-2xl bg-gray-900 p-5 ring-1 ring-white/10"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="mb-4 flex items-center justify-between">
          <div>
            <h2 className="text-lg font-semibold text-white">Power</h2>
            <p className="text-sm text-gray-400">PC: {tile.label}</p>
          </div>
          <button
            onClick={onClose}
            className="rounded-full p-3 text-gray-400 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500"
            aria-label="Close"
          >
            <X className="h-6 w-6" />
          </button>
        </div>

        <div className="grid grid-cols-2 gap-3">
          {pc.isLive ? (
            <>
              <button
                onClick={() => run(pc.lock)}
                className="flex h-16 items-center gap-3 rounded-xl bg-white/[0.07] px-4 text-left ring-1 ring-white/10 active:scale-[0.98] focus:outline-none focus:ring-2 focus:ring-green-500"
              >
                <Lock className="h-6 w-6 text-gray-200" aria-hidden />
                <span className="font-semibold text-white">Lock</span>
              </button>
              <HoldButton icon={RotateCcw} label="Restart" hint="Hold to restart" onConfirm={() => run(pc.restart)} />
              <HoldButton icon={Power} label="Shut down" hint="Hold to shut down" onConfirm={() => run(pc.shutDown)} />
            </>
          ) : (
            <button
              onClick={() => run(pc.wake)}
              disabled={!tile.tapWakes}
              className="col-span-2 flex h-16 items-center gap-3 rounded-xl bg-green-500/15 px-4 text-left ring-1 ring-green-500/40 active:scale-[0.98] focus:outline-none focus:ring-2 focus:ring-green-500 disabled:opacity-40"
            >
              <Power className="h-6 w-6 text-green-400" aria-hidden />
              <span className="font-semibold text-white">
                {tile.kind === "waking" ? "Waking the PC…" : "Turn on PC"}
              </span>
            </button>
          )}
          <HoldButton
            icon={Moon}
            label="Goodnight"
            hint={pc.isLive ? "Hold: PC off, then this hub" : "Hold to turn this hub off"}
            tone="calm"
            onConfirm={() => void goodnight()}
          />
        </div>
      </div>
    </div>
  );
}
