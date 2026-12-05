import { Link } from "react-router-dom";
import { House } from "lucide-react";
import { usePc } from "../hooks/usePc";
import { useMasterVolume } from "../hooks/useMasterVolume";
import { useClearOfDiscordCorner } from "../hooks/useClearOfDiscordCorner";
import { OutputList } from "../components/audio/OutputList";
import { Mixer } from "../components/audio/Mixer";
import { VolumeControl } from "../components/playback/VolumeControl";
import { DiscordLayer } from "../components/discord/DiscordLayer";
import { ErrorMessage } from "../components/ErrorMessage";

/**
 * The full Audio view, opened from the home tile's "⋯" or a long press.
 *
 * The master volume and outputs are on the right, under the header, where the Discord
 * call box (top-left, as on every page) can never cover them. The per-app mixer is on
 * the left and starts below the call box when there is one.
 */
export function AudioPage() {
  const pc = usePc();
  const master = useMasterVolume();
  const { ref: mixerRef, padding: mixerPadding } = useClearOfDiscordCorner<HTMLElement>();

  return (
    <div className="relative flex h-screen w-full flex-col overflow-hidden bg-black bg-[radial-gradient(ellipse_at_top,#1f2937_0%,#000_70%)]">
      <div className="relative z-20 flex h-full flex-col p-6 pt-4">
        {/* Calls still ring here; the call box takes the top-left corner as on home. */}
        <DiscordLayer>
          {pc.error && <ErrorMessage message={pc.error} onDismiss={pc.clearError} />}
        </DiscordLayer>

        <header className="mb-4 flex items-center justify-end gap-3">
          {pc.status && <span className="text-sm text-amber-300">{pc.status}</span>}
          <h1 className="text-xl font-semibold text-white">Audio</h1>
          <Link
            to="/"
            className="ml-2 flex items-center gap-2 rounded-full bg-white/10 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-white/20 focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
            aria-label="Home"
          >
            <House className="h-5 w-5" />
            Home
          </Link>
        </header>

        <div className={`grid min-h-0 flex-1 grid-cols-2 gap-6 ${pc.isLive ? "" : "opacity-60"}`}>
          <section
            ref={mixerRef}
            className="flex min-h-0 flex-col"
            style={{ paddingTop: mixerPadding }}
          >
            <h2 className="mb-2 text-xs font-semibold uppercase tracking-wider text-gray-400">Mixer</h2>
            <div className="min-h-0 flex-1 overflow-y-auto pr-1">
              <Mixer isLive={pc.isLive} />
            </div>
          </section>

          <section className="flex min-h-0 flex-col gap-5 overflow-y-auto">
            <div>
              <h2 className="mb-2 text-xs font-semibold uppercase tracking-wider text-gray-400">
                Volume{master.isAvailable ? ` · ${master.volume}%` : ""}
              </h2>
              <VolumeControl
                volume={master.volume}
                isMuted={master.isMuted}
                onVolumeChange={master.onVolumeChange}
                onMuteToggle={master.onMuteToggle}
                variant="wide"
                label="PC volume"
              />
            </div>

            <div>
              <h2 className="mb-2 text-xs font-semibold uppercase tracking-wider text-gray-400">Output</h2>
              <OutputList
                outputs={pc.audio?.outputs ?? []}
                switchingTo={pc.switchingTo}
                isLive={pc.isLive}
                onSelect={(id) => void pc.switchOutput(id)}
              />
            </div>
          </section>
        </div>
      </div>
    </div>
  );
}
