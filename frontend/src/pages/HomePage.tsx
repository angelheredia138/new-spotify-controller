import { useNavigate } from "react-router-dom";
import { Headphones, Monitor, Music, Phone, Power } from "lucide-react";
import { usePlayback } from "../hooks/usePlayback";
import { usePlaybackSync } from "../hooks/usePlaybackSync";
import { ClockWeather } from "../components/home/ClockWeather";
import { HubTile } from "../components/home/HubTile";
import { NowPlayingTile } from "../components/home/NowPlayingTile";
import { DiscordLayer } from "../components/discord/DiscordLayer";
import { ErrorMessage } from "../components/ErrorMessage";

/**
 * The home screen: clock and weather on top, what's playing (only while something is),
 * and a row of tiles that open each part of the hub.
 *
 * Discord sits on top exactly as it does on the player, so calls and message toasts
 * reach the user whichever screen is showing.
 */
export function HomePage() {
  const navigate = useNavigate();
  const {
    currentTrack,
    isPlaying,
    error,
    play,
    pause,
    skipNext,
    syncPlaybackState,
    clearError,
  } = usePlayback();

  // Keep "what's playing" current while home is showing.
  usePlaybackSync();

  const openPlayer = () => navigate("/media");

  return (
    <div className="relative flex h-screen w-full flex-col overflow-hidden bg-black bg-[radial-gradient(ellipse_at_top_left,#1f2937_0%,#000_65%)]">
      <div className="relative z-20 flex h-full flex-col p-6">
        <DiscordLayer>
          {error && (
            <ErrorMessage
              message={error}
              onRetry={syncPlaybackState}
              onDismiss={clearError}
            />
          )}
        </DiscordLayer>

        <ClockWeather />

        {/* Pushes what's playing and the tiles to the bottom. */}
        <div className="flex-1" />

        {currentTrack && (
          <div className="mb-3">
            <NowPlayingTile
              track={currentTrack}
              isPlaying={isPlaying}
              onOpen={openPlayer}
              onPlay={play}
              onPause={pause}
              onSkipNext={skipNext}
            />
          </div>
        )}

        <div className="grid grid-cols-5 gap-3">
          <HubTile icon={Music} label="Music" detail="Spotify" onClick={openPlayer} />
          <HubTile icon={Phone} label="Discord" detail="Soon" />
          <HubTile icon={Headphones} label="Audio" detail="Soon" />
          <HubTile icon={Monitor} label="Display" detail="Soon" />
          <HubTile icon={Power} label="Power" detail="Soon" />
        </div>
      </div>
    </div>
  );
}
