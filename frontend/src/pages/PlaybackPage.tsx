import { useEffect, useRef, useState, useCallback } from "react";
import { usePlayback } from "../hooks/usePlayback";
import { useProgressTimer } from "../hooks/useProgressTimer";
import { useVolumeControl } from "../hooks/useVolumeControl";
import { UserHeader } from "../components/playback/UserHeader";
import { PlaylistSelector } from "../components/playback/PlaylistSelector";
import { NowPlaying } from "../components/playback/NowPlaying";
import { ProgressBar } from "../components/playback/ProgressBar";
import { PlaybackControls } from "../components/playback/PlaybackControls";
import { VolumeControl } from "../components/playback/VolumeControl";
import { LoadingSpinner } from "../components/LoadingSpinner";
import { ErrorMessage } from "../components/ErrorMessage";
import { DiscordLayer } from "../components/discord/DiscordLayer";
import {
  AnimatedBackground,
  type SwipeDirection,
} from "../components/playback/AnimatedBackground";

/**
 * Main playback page — displays now playing info and playback controls.
 * Composes UserHeader, NowPlaying, and PlaybackControls with an animated
 * blurred background derived from artist/album artwork.
 */
export function PlaybackPage() {
  const {
    currentTrack,
    isPlaying,
    shuffleState,
    durationMs,
    volumePercent,
    isLoading,
    error,
    syncPlaybackState,
    play,
    pause,
    skipNext,
    skipPrevious,
    toggleShuffle,
    restart,
    seekTo,
    clearError,
  } = usePlayback();

  // Continuous sync loop + derived playback position for the progress bar
  const progressMs = useProgressTimer();

  // Volume control with debounce + mute
  const { volume, isMuted, onVolumeChange, onMuteToggle } =
    useVolumeControl(volumePercent);

  // ── Background transition state (ephemeral, UI-only) ──
  const [swipeDirection, setSwipeDirection] = useState<SwipeDirection>("none");
  const prevTrackId = useRef<string | null>(null);

  // Resolve background image: artistImageUrl -> albumImageUrl -> null
  const backgroundImageUrl =
    currentTrack?.artistImageUrl ?? currentTrack?.albumImageUrl ?? null;

  // Detect track changes and set default swipe direction (auto-advance = left)
  useEffect(() => {
    const trackId = currentTrack?.trackId ?? null;
    if (trackId && trackId !== prevTrackId.current) {
      // If direction wasn't already set by a manual skip action, default to "left"
      setSwipeDirection((prev) => (prev === "none" ? "left" : prev));
      prevTrackId.current = trackId;
    }
  }, [currentTrack?.trackId]);

  // Wrap skip actions to set swipe direction BEFORE the API call
  const handleSkipNext = useCallback(async () => {
    setSwipeDirection("left");
    await skipNext();
  }, [skipNext]);

  const handleSkipPrevious = useCallback(async () => {
    setSwipeDirection("right");
    await skipPrevious();
  }, [skipPrevious]);

  const handleTransitionEnd = useCallback(() => {
    setSwipeDirection("none");
  }, []);

  // Load initial playback state on mount.
  useEffect(() => {
    syncPlaybackState();
  }, [syncPlaybackState]);

  if (isLoading) {
    return <LoadingSpinner message="Loading playback..." />;
  }

  return (
    <div className="relative flex min-h-screen w-full flex-col overflow-hidden bg-black">
      {/* z-0: Animated blurred background */}
      <AnimatedBackground
        imageUrl={backgroundImageUrl}
        swipeDirection={swipeDirection}
        onTransitionEnd={handleTransitionEnd}
      />

      {/* z-10: Dark overlay for text readability */}
      <div className="pointer-events-none absolute inset-0 z-10 bg-black opacity-50" />

      {/* z-20: All interactive content */}
      <div className="relative z-20 flex min-h-screen flex-col">
        {/* User profile + logout */}
        <UserHeader />

        {/* Playlist selector */}
        <div className="absolute right-4 top-16">
          <PlaylistSelector />
        </div>

        {/* Error notification */}
        {error && (
          <div className="absolute left-4 top-4 z-30 max-w-sm">
            <ErrorMessage
              message={error}
              onRetry={syncPlaybackState}
              onDismiss={clearError}
            />
          </div>
        )}

        {/* Discord call control: status, call bar, sheet, incoming-call overlay */}
        <DiscordLayer />

        {/* Main content: pushes everything to the bottom */}
        <div className="flex flex-1 flex-col justify-end p-4 pb-4 sm:p-6 sm:pb-8">
          {/* Now playing info (bottom-left area) */}
          <div className="mb-4">
            <NowPlaying currentTrack={currentTrack} />
          </div>

          {/* Progress bar */}
          <div className="mb-4">
            <ProgressBar
              progressMs={progressMs}
              durationMs={durationMs}
              onSeek={seekTo}
            />
          </div>

          {/* Playback controls + Volume */}
          <div className="flex items-center">
            {/* Spacer to center controls */}
            <div className="flex-1" />

            <PlaybackControls
              isPlaying={isPlaying}
              shuffleState={shuffleState}
              onPlay={play}
              onPause={pause}
              onSkipNext={handleSkipNext}
              onSkipPrevious={handleSkipPrevious}
              onToggleShuffle={toggleShuffle}
              onRestart={restart}
            />

            {/* Volume control */}
            <div className="flex flex-1 justify-end">
              <VolumeControl
                volume={volume}
                isMuted={isMuted}
                onVolumeChange={onVolumeChange}
                onMuteToggle={onMuteToggle}
              />
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
