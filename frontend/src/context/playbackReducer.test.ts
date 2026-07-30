import { describe, it, expect } from "vitest";
import type { CurrentTrack } from "../models/playback";
import {
  PlaybackActionType,
  initialPlaybackState,
  playbackReducer,
  type PlaybackAction,
  type PlaybackState,
} from "./playbackReducer";
import { deriveProgressMs } from "../utils/progress";

/** Builds a track, varying only what a test cares about. */
function track(overrides: Partial<CurrentTrack> = {}): CurrentTrack {
  return {
    title: "Track",
    artist: "Artist",
    albumImageUrl: null,
    artistImageUrl: null,
    progressMs: 0,
    durationMs: 200_000,
    trackId: "track-a",
    ...overrides,
  };
}

/** Builds a SYNC_STATE action with sensible defaults. */
function sync(
  overrides: Partial<Extract<PlaybackAction, { type: "SYNC_STATE" }>> = {},
): PlaybackAction {
  return {
    type: PlaybackActionType.SyncState,
    currentTrack: track(),
    isPlaying: true,
    shuffleState: false,
    progressMs: 0,
    durationMs: 200_000,
    volumePercent: 50,
    at: 1_000,
    ...overrides,
  };
}

/** A state already playing a known track, as after one successful sync. */
function playingState(overrides: Partial<PlaybackState> = {}): PlaybackState {
  return playbackReducer(initialPlaybackState, {
    ...sync(),
    ...overrides,
  } as PlaybackAction);
}

describe("track transitions", () => {
  it("adopts a new track when the server reports a different trackId", () => {
    const state = playingState();

    const next = playbackReducer(
      state,
      sync({
        currentTrack: track({ trackId: "track-b", title: "Next" }),
        progressMs: 1_200,
        at: 205_000,
      }),
    );

    expect(next.currentTrack?.trackId).toBe("track-b");
    expect(next.anchorProgressMs).toBe(1_200);
    expect(next.anchorAt).toBe(205_000);
  });

  it("detects a transition between tracks of identical duration", () => {
    // The old code inferred transitions from a local counter reaching durationMs,
    // so two tracks of the same length were indistinguishable.
    const state = playingState();

    const next = playbackReducer(
      state,
      sync({
        currentTrack: track({ trackId: "track-b", durationMs: 200_000 }),
        durationMs: 200_000,
        progressMs: 500,
        at: 210_000,
      }),
    );

    expect(next.currentTrack?.trackId).toBe("track-b");
    expect(next.anchorProgressMs).toBe(500);
  });

  it("keeps polling state coherent across ten consecutive transitions", () => {
    let state = playingState();

    for (let i = 0; i < 10; i++) {
      state = playbackReducer(
        state,
        sync({
          currentTrack: track({ trackId: `track-${i}` }),
          progressMs: 0,
          at: 3_000 * (i + 1),
        }),
      );

      expect(state.currentTrack?.trackId).toBe(`track-${i}`);
      expect(state.isPlaying).toBe(true);
    }
  });
});

describe("missing track handling", () => {
  it("retains the last track through a single stopped sync", () => {
    // The inter-track gap: Spotify answers 204 for a beat.
    const state = playingState();

    const next = playbackReducer(
      state,
      sync({ currentTrack: null, isPlaying: false, durationMs: 0, at: 200_100 }),
    );

    expect(next.currentTrack?.trackId).toBe("track-a");
    expect(next.durationMs).toBe(200_000);
  });

  it("clears the track once playback is confirmed stopped twice running", () => {
    let state = playingState();

    state = playbackReducer(
      state,
      sync({ currentTrack: null, isPlaying: false, durationMs: 0, at: 200_100 }),
    );
    state = playbackReducer(
      state,
      sync({ currentTrack: null, isPlaying: false, durationMs: 0, at: 203_100 }),
    );

    expect(state.currentTrack).toBeNull();
  });

  it("retains the track for the whole of an ad break", () => {
    // Ads report is_playing with no item, and last far longer than two syncs.
    let state = playingState();

    for (let i = 0; i < 12; i++) {
      state = playbackReducer(
        state,
        sync({ currentTrack: null, isPlaying: true, at: 200_000 + i * 3_000 }),
      );
      expect(state.currentTrack?.trackId).toBe("track-a");
    }
  });

  it("resets the stopped-sync count when a track reappears", () => {
    let state = playingState();

    state = playbackReducer(
      state,
      sync({ currentTrack: null, isPlaying: false, at: 200_100 }),
    );
    state = playbackReducer(state, sync({ at: 203_100 }));
    state = playbackReducer(
      state,
      sync({ currentTrack: null, isPlaying: false, at: 206_100 }),
    );

    expect(state.currentTrack?.trackId).toBe("track-a");
  });
});

describe("command suppression", () => {
  it("ignores a sync that still reports the pre-command state", () => {
    let state = playingState();

    state = playbackReducer(state, {
      type: PlaybackActionType.SetPlaying,
      isPlaying: false,
      at: 10_000,
    });

    // Spotify has not applied the pause yet.
    state = playbackReducer(
      state,
      sync({ isPlaying: true, progressMs: 12_000, at: 10_100 }),
    );

    expect(state.isPlaying).toBe(false);
  });

  it("accepts server state once the suppression window has passed", () => {
    let state = playingState();

    state = playbackReducer(state, {
      type: PlaybackActionType.SetPlaying,
      isPlaying: false,
      at: 10_000,
    });
    state = playbackReducer(state, sync({ isPlaying: true, at: 12_000 }));

    expect(state.isPlaying).toBe(true);
  });

  it("lets a changed track override suppression immediately", () => {
    let state = playingState();

    state = playbackReducer(state, {
      type: PlaybackActionType.SetPlaying,
      isPlaying: false,
      at: 10_000,
    });
    state = playbackReducer(
      state,
      sync({
        currentTrack: track({ trackId: "track-b" }),
        isPlaying: true,
        progressMs: 900,
        at: 10_100,
      }),
    );

    expect(state.currentTrack?.trackId).toBe("track-b");
    expect(state.isPlaying).toBe(true);
    expect(state.anchorProgressMs).toBe(900);
  });

  it("protects an in-flight seek from being stomped", () => {
    let state = playingState();

    state = playbackReducer(state, {
      type: PlaybackActionType.SetProgress,
      progressMs: 150_000,
      at: 20_000,
    });
    state = playbackReducer(state, sync({ progressMs: 3_000, at: 20_100 }));

    expect(state.anchorProgressMs).toBe(150_000);
  });
});

describe("progress derivation", () => {
  it("advances with the clock while playing", () => {
    const state = playingState();

    expect(deriveProgressMs(state, state.anchorAt + 5_000)).toBe(5_000);
  });

  it("never exceeds the track duration, however long the tab slept", () => {
    const state = playingState();

    // Five minutes of a blanked display on a track of 200 seconds.
    expect(deriveProgressMs(state, state.anchorAt + 300_000)).toBe(200_000);
  });

  it("freezes while paused", () => {
    let state = playingState();

    state = playbackReducer(state, {
      type: PlaybackActionType.SetPlaying,
      isPlaying: false,
      at: state.anchorAt + 30_000,
    });

    expect(deriveProgressMs(state, state.anchorAt + 999_000)).toBe(30_000);
  });

  it("is never negative", () => {
    const state = playingState();

    expect(deriveProgressMs(state, state.anchorAt - 10_000)).toBe(0);
  });

  it("reports zero when no duration is known", () => {
    expect(deriveProgressMs(initialPlaybackState, 50_000)).toBe(0);
  });
});

describe("volume", () => {
  it("stays null until the server reports a real value", () => {
    expect(initialPlaybackState.volumePercent).toBeNull();

    const state = playbackReducer(
      initialPlaybackState,
      sync({ volumePercent: null }),
    );

    expect(state.volumePercent).toBeNull();
  });

  it("keeps the last known volume when a sync omits it", () => {
    let state = playbackReducer(initialPlaybackState, sync({ volumePercent: 70 }));
    state = playbackReducer(state, sync({ volumePercent: null, at: 4_000 }));

    expect(state.volumePercent).toBe(70);
  });
});
