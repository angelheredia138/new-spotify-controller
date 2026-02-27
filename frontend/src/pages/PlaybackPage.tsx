import { useEffect } from "react";
import { usePlayback } from "../hooks/usePlayback";
import { UserHeader } from "../components/playback/UserHeader";
import { NowPlaying } from "../components/playback/NowPlaying";
import { PlaybackControls } from "../components/playback/PlaybackControls";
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
    isLoading,
    error,
    syncPlaybackState,
    play,
    pause,
    skipNext,
    skipPrevious,
    toggleShuffle,
    restart,
    clearError,
  } = usePlayback();

  // Load initial playback state on mount.
  useEffect(() => {
    syncPlaybackState();
  }, [syncPlaybackState]);

  if (isLoading) {
    return <LoadingSpinner message="Loading playback..." />;
  }

  return (
    <div className="relative flex min-h-screen flex-col bg-black">
      {/* User profile + logout (top-right) */}
      <UserHeader />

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
        <div className="mb-8">
          <NowPlaying currentTrack={currentTrack} />
        </div>

        {/* Playback controls (bottom-center) */}
        <div className="flex justify-center">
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
        </div>
      </div>
    </div>
  );
}
