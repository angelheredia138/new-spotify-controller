import { useNavigate } from "react-router-dom";
import { Monitor, Music, Phone, Power } from "lucide-react";
import { usePlayback } from "../hooks/usePlayback";
import { usePlaybackSync } from "../hooks/usePlaybackSync";
import { useVolumeControl } from "../hooks/useVolumeControl";
import { useMasterVolume } from "../hooks/useMasterVolume";
import { usePc } from "../hooks/usePc";
import { chooseNowPlaying, currentOutput, nextOutput, outputName } from "../context/pcReducer";
import { artworkSrc } from "../services/pcService";
import { Clock, WeatherNow } from "../components/home/ClockWeather";
import { HubTile } from "../components/home/HubTile";
import { NowPlayingTile } from "../components/home/NowPlayingTile";
import { outputIcon } from "../components/audio/OutputList";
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
  const pc = usePc();

  // Keep "what's playing" current while home is showing.
  usePlaybackSync();

  // The slider is the PC's master volume whenever the PC is there; Spotify's otherwise
  // (Spotify playing on a phone while the PC is off).
  const spotifyVolume = useVolumeControl(volumePercent);
  const masterVolume = useMasterVolume();
  const slider = masterVolume.isAvailable ? masterVolume : spotifyVolume;

  const openPlayer = () => navigate("/media");
  const openAudio = () => navigate("/audio");

  const source = chooseNowPlaying(pc.media, currentTrack !== null, isPlaying);

  // The Audio tile: one tap flips the output; "⋯" or a long press opens the full view.
  const output = currentOutput(pc.audio);
  const target = nextOutput(pc.audio);
  const switching = pc.audio?.outputs.find((o) => o.id === pc.switchingTo) ?? null;
  let audioDetail: string;
  if (!pc.isLive) {
    audioDetail = pc.status ?? "Unavailable";
  } else if (switching) {
    audioDetail = `→ ${outputName(switching)}`;
  } else {
    audioDetail = output ? outputName(output) : "No output";
  }
  const AudioIcon = outputIcon(switching ?? output);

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
          {pc.error && <ErrorMessage message={pc.error} onDismiss={pc.clearError} />}
        </DiscordLayer>

        <div className="absolute right-6 top-5">
          <WeatherNow />
        </div>

        {/* The clock, centred in whatever space the bottom row leaves. */}
        <div className="flex flex-1 items-center justify-center pt-8">
          <Clock />
        </div>

        {source === "spotify" && currentTrack && (
          <div className="mb-3">
            <NowPlayingTile
              title={currentTrack.title}
              artist={currentTrack.artist}
              imageUrl={currentTrack.albumImageUrl}
              isPlaying={isPlaying}
              onOpen={openPlayer}
              onPlayPause={isPlaying ? pause : play}
              onSkipNext={skipNext}
              {...slider}
            />
          </div>
        )}

        {source === "pc" && pc.media && (
          <div className="mb-3">
            <NowPlayingTile
              title={pc.media.title}
              artist={pc.media.artist}
              source={pc.media.appName}
              imageUrl={pc.media.artworkUrl ? artworkSrc(pc.media.artworkUrl) : null}
              isPlaying={pc.media.isPlaying}
              onPlayPause={pc.media.canPlayPause ? () => void pc.playPause() : undefined}
              onSkipNext={pc.media.canNext ? () => void pc.next() : undefined}
              {...slider}
            />
          </div>
        )}

        <div className="grid grid-cols-5 gap-3">
          <HubTile icon={Music} label="Music" detail="Spotify" onClick={openPlayer} />
          <HubTile icon={Phone} label="Discord" detail="Soon" />
          <HubTile
            icon={AudioIcon}
            label="Audio"
            detail={audioDetail}
            isActive={pc.isLive}
            onClick={pc.isLive && target && !switching ? () => void pc.switchOutput(target.id) : openAudio}
            onMore={openAudio}
            moreLabel="Open audio settings"
          />
          <HubTile icon={Monitor} label="Display" detail="Soon" />
          <HubTile icon={Power} label="Power" detail="Soon" />
        </div>
      </div>
    </div>
  );
}
