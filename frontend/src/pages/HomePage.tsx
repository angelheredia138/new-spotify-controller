import { Fragment, useEffect, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { Monitor, Music, Power } from "lucide-react";
import { usePlayback } from "../hooks/usePlayback";
import { usePlaybackSync } from "../hooks/usePlaybackSync";
import { useVolumeControl } from "../hooks/useVolumeControl";
import { useMasterVolume } from "../hooks/useMasterVolume";
import { usePc } from "../hooks/usePc";
import { chooseNowPlaying, currentOutput, displayTile, nextOutput, outputName, powerTile } from "../context/pcReducer";
import { artworkSrc } from "../services/pcService";
import { Clock, WeatherNow } from "../components/home/ClockWeather";
import { HubTile } from "../components/home/HubTile";
import { DiscordTile, useDiscordTileShown } from "../components/home/DiscordTile";
import { DualMonitorIcon } from "../components/home/TileIcons";
import { AmbientScreen, type AmbientTrack } from "../components/home/AmbientScreen";
import { useIdle } from "../hooks/useIdle";
import { NowPlayingTile } from "../components/home/NowPlayingTile";
import { outputIcon } from "../components/audio/OutputList";
import { DiscordLayer } from "../components/discord/DiscordLayer";
import { PowerSheet } from "../components/power/PowerSheet";
import { GoodnightScreen } from "../components/power/GoodnightScreen";
import { MissedTextsBadge } from "../components/phone/MissedTextsBadge";
import { MissedTextsSheet } from "../components/phone/MissedTextsSheet";
import { ErrorMessage } from "../components/ErrorMessage";
import { useSettings } from "../context/SettingsContext";
import { visibleTileIds } from "../utils/themes";
import type { TileId } from "../models/settings";

/**
 * Column widths. minmax(0, …) lets a tile shrink below its text (which truncates);
 * plain 1fr would grow to fit it and push the row off the screen. The in-call Discord
 * tile is a little wider, for its phone icon and three buttons.
 */
const DISCORD_TILE_WIDTH = "minmax(0, 1.4fr)";

/**
 * The home screen.
 *
 * The top edge is a status row: Discord (calls, message toasts) in the top-left corner
 * exactly as on the player, the weather in the top-right with the missed-texts badge
 * beside it. The clock sits centred in the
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

  // The album tint follows the cover on the now-playing bar.
  const { settings, setTintArt } = useSettings();
  let coverArt: string | null = null;
  if (source === "spotify") {
    coverArt = currentTrack?.albumImageUrl ?? null;
  } else if (source === "pc" && pc.media?.artworkUrl) {
    coverArt = artworkSrc(pc.media.artworkUrl);
  }
  useEffect(() => setTintArt(coverArt), [coverArt, setTintArt]);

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

  // The Power tile: turns the PC on while it's off; otherwise opens the power panel.
  const [powerOpen, setPowerOpen] = useState(false);
  const [saidGoodnight, setSaidGoodnight] = useState(false);
  const [missedOpen, setMissedOpen] = useState(false);
  const power = powerTile(pc);

  // The Display tile: one tap detaches or restores the second monitor.
  const display = displayTile(pc, pc.displaySwitchingTo);
  const displayTarget = display.target;

  // The tiles, in the order and selection chosen in the settings.
  const tiles: Record<TileId, ReactNode> = {
    music: <HubTile icon={Music} label="Music" detail="Spotify" onClick={openPlayer} />,
    discord: <DiscordTile />,
    audio: (
      <HubTile
        icon={AudioIcon}
        label="Audio"
        detail={audioDetail}
        isActive={pc.isLive}
        isBusy={switching !== null}
        onClick={pc.isLive && target && !switching ? () => void pc.switchOutput(target.id) : openAudio}
        onMore={openAudio}
        moreLabel="Open audio settings"
      />
    ),
    display: (
      <HubTile
        icon={display.isMainOnly ? Monitor : DualMonitorIcon}
        label="Display"
        detail={display.detail}
        isActive={display.isMainOnly}
        isBusy={pc.displaySwitchingTo !== null}
        onClick={displayTarget ? () => void pc.setDisplayMode(displayTarget) : undefined}
      />
    ),
    power: (
      <HubTile
        icon={Power}
        label="Power"
        detail={power.detail}
        isActive={power.kind === "on"}
        isBusy={power.kind === "waking"}
        onClick={power.tapWakes ? () => void pc.wake() : () => setPowerOpen(true)}
        onMore={() => setPowerOpen(true)}
        moreLabel="Open power options"
      />
    ),
  };
  // Ambient mode after a while without a touch: the cover of whatever plays, or a big
  // clock. Waking closes any sheet that was open, so a tap lands on a clean home.
  const { isIdle, wake } = useIdle(settings.ambientMinutes ?? 2);
  const wakeHome = () => {
    setPowerOpen(false);
    setMissedOpen(false);
    wake();
  };
  let ambientTrack: AmbientTrack | null = null;
  if (source === "spotify" && currentTrack && isPlaying) {
    ambientTrack = { title: currentTrack.title, artist: currentTrack.artist, imageUrl: currentTrack.albumImageUrl };
  } else if (source === "pc" && pc.media?.isPlaying) {
    ambientTrack = { title: pc.media.title, artist: pc.media.artist ?? "", imageUrl: coverArt };
  }

  // Discord's tile is there only during a call.
  const inCall = useDiscordTileShown();
  const shownTiles = visibleTileIds(settings.tiles).filter((id) => id !== "discord" || inCall);
  const columns = shownTiles.map((id) => (id === "discord" ? DISCORD_TILE_WIDTH : "minmax(0, 1fr)")).join(" ");

  return (
    <div className="relative flex h-screen w-full flex-col overflow-hidden hub-bg">
      <div className="relative z-20 flex h-full flex-col p-6">
        {/* Inside this layer, under the Discord corner and its overlays, so calls and
            toasts still show over ambient mode. */}
        {isIdle && <AmbientScreen track={ambientTrack} onWake={wakeHome} />}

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

        <div className="absolute right-6 top-5 flex items-start gap-4">
          <div className="pt-1.5">
            <MissedTextsBadge onOpen={() => setMissedOpen(true)} />
          </div>
          <WeatherNow />
        </div>

        {/* The clock, centred in whatever space the bottom row leaves. */}
        <div className="flex flex-1 items-center justify-center">
          <Clock onLongPress={() => navigate("/settings")} />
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

        <div className="grid gap-3" style={{ gridTemplateColumns: columns }}>
          {shownTiles.map((id) => (
            <Fragment key={id}>{tiles[id]}</Fragment>
          ))}
        </div>
      </div>

      {powerOpen && !isIdle && <PowerSheet onClose={() => setPowerOpen(false)} onGoodnight={() => setSaidGoodnight(true)} />}
      {missedOpen && !isIdle && <MissedTextsSheet onClose={() => setMissedOpen(false)} />}
      {saidGoodnight && <GoodnightScreen />}
    </div>
  );
}
