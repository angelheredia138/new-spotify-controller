import { useEffect } from "react";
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

/**
 * Main playback page — displays now playing info and playback controls.
 * Composes UserHeader, NowPlaying, and PlaybackControls.
 */
export function PlaybackPage() {
  const {
    currentTrack,
    isPlaying,
    shuffleState,
    progressMs,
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

  // Start local progress timer + 3s sync interval
  useProgressTimer();

  // Volume control with debounce + mute
  const { volume, isMuted, onVolumeChange, onMuteToggle } =
    useVolumeControl(volumePercent);

  // Load initial playback state on mount.
  useEffect(() => {
    syncPlaybackState();
  }, [syncPlaybackState]);

  if (isLoading) {
    return <LoadingSpinner message="Loading playback..." />;
  }

  return (
    <div className="relative flex min-h-screen flex-col bg-black">
      {/* User profile + logout */}
      <UserHeader />

      {/* Playlist selector */}
      <div className="absolute right-4 top-16">
        <PlaylistSelector />
      </div>

      {/* Error notification */}
      {error && (
        <div className="absolute left-4 top-4 z-10 max-w-sm">
          <ErrorMessage
            message={error}
            onRetry={syncPlaybackState}
            onDismiss={clearError}
          />
        </div>
      )}

      {/* Main content: pushes everything to the bottom */}
      <div className="flex flex-1 flex-col justify-end p-6 pb-8">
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
            onSkipNext={skipNext}
            onSkipPrevious={skipPrevious}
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
  );
}
