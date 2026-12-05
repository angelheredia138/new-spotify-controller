import { useNavigate } from "react-router-dom";
import { Headphones, Monitor, Music, Phone, Power } from "lucide-react";
import { usePlayback } from "../hooks/usePlayback";
import { usePlaybackSync } from "../hooks/usePlaybackSync";
import { useVolumeControl } from "../hooks/useVolumeControl";
import { Clock, WeatherNow } from "../components/home/ClockWeather";
import { HubTile } from "../components/home/HubTile";
import { NowPlayingTile } from "../components/home/NowPlayingTile";
import { DiscordLayer } from "../components/discord/DiscordLayer";
import { ErrorMessage } from "../components/ErrorMessage";

/**
 * The home screen.
 *
 * The top edge is a status row: Discord (calls, message toasts) in the top-left corner
 * exactly as on the player, the weather in the top-right. The clock sits centred in the
 * open space below it, where a call box can never cover it. What's playing (only while
 * something is) and the tiles sit along the bottom.
 */
export function HomePage() {
  const navigate = useNavigate();
  const {
    currentTrack,
    isPlaying,
    volumePercent,
    error,
    play,
    pause,
    skipNext,
    syncPlaybackState,
    clearError,
  } = usePlayback();

  // Keep "what's playing" current while home is showing.
  usePlaybackSync();

  const { volume, isMuted, onVolumeChange, onMuteToggle } =
    useVolumeControl(volumePercent);

  const openPlayer = () => navigate("/media");

  return (
    <div className="relative flex h-screen w-full flex-col overflow-hidden bg-black bg-[radial-gradient(ellipse_at_top,#1f2937_0%,#000_70%)]">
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

        <div className="absolute right-6 top-5">
          <WeatherNow />
        </div>

        {/* The clock, centred in whatever space the bottom row leaves. */}
        <div className="flex flex-1 items-center justify-center pt-8">
          <Clock />
        </div>

        {currentTrack && (
          <div className="mb-3">
            <NowPlayingTile
              track={currentTrack}
              isPlaying={isPlaying}
              onOpen={openPlayer}
              onPlay={play}
              onPause={pause}
              onSkipNext={skipNext}
              volume={volume}
              isMuted={isMuted}
              onVolumeChange={onVolumeChange}
              onMuteToggle={onMuteToggle}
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
