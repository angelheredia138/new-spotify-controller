import { describe, expect, it } from "vitest";
import type { PcAudio, PcMedia, PcState } from "../models/pc";
import {
  chooseNowPlaying,
  currentOutput,
  describePcStatus,
  initialPcState,
  nextOutput,
  outputName,
  PcActionType,
  pcReducer,
  selectPcView,
} from "./pcReducer";

const speakers = { id: "sp", name: "XV240Y X1 (NVIDIA High Definition Audio)", label: "Speakers", isDefault: true };
const headphones = { id: "hp", name: "Headphones (High Definition Audio Device)", label: "Headphones", isDefault: false };
const monitor = { id: "m2", name: "24G1WG4 (NVIDIA High Definition Audio)", label: null, isDefault: false };

const audio: PcAudio = { outputs: [speakers, headphones, monitor], volume: 40, isMuted: false };

const media: PcMedia = {
  appName: "Chrome",
  title: "A video",
  artist: "A channel",
  albumTitle: null,
  isPlaying: true,
  canPlayPause: true,
  canNext: true,
  canPrevious: false,
  isSpotify: false,
  artworkUrl: "/api/pc/media/artwork?v=abc",
};

function pcState(overrides: Partial<PcState> = {}): PcState {
  return {
    agent: { link: "connected", lastSeenAt: null },
    isStale: false,
    audio,
    media,
    ...overrides,
  };
}

describe("selectPcView", () => {
  it("is live only with the stream open and a connected, synced agent", () => {
    const open = pcReducer(initialPcState, { type: PcActionType.SocketChanged, isOpen: true });
    const live = pcReducer(open, { type: PcActionType.StateReceived, state: pcState() });

    expect(selectPcView(live).isLive).toBe(true);
    expect(selectPcView(live).media?.title).toBe("A video");

    const lost = pcReducer(live, {
      type: PcActionType.StateReceived,
      state: pcState({ agent: { link: "lost", lastSeenAt: null }, isStale: true }),
    });
    const view = selectPcView(lost);
    expect(view.isLive).toBe(false);
    expect(view.status).toBe("PC asleep or off");
    // The last audio is kept for display, but nothing shows as playing.
    expect(view.audio?.volume).toBe(40);
    expect(view.media).toBeNull();
  });

  it("drops what's playing while the stream itself is down", () => {
    const live = pcReducer(
      { ...initialPcState, isSocketOpen: true },
      { type: PcActionType.StateReceived, state: pcState() },
    );
    const closed = pcReducer(live, { type: PcActionType.SocketChanged, isOpen: false });

    expect(selectPcView(closed).media).toBeNull();
    expect(selectPcView(closed).status).toBe("Reconnecting…");
  });
});

describe("describePcStatus", () => {
  it.each([
    ["offline", false, "PC agent off"],
    ["lost", true, "PC asleep or off"],
    ["disabled", true, "Not set up"],
    ["connected", true, "Syncing…"],
    ["connected", false, null],
  ] as const)("link %s, stale %s → %s", (link, isStale, message) => {
    expect(describePcStatus(pcState({ agent: { link, lastSeenAt: null }, isStale }), true)).toBe(message);
  });
});

describe("outputs", () => {
  it("names an output by its label, else Windows' name without the adapter", () => {
    expect(outputName(speakers)).toBe("Speakers");
    expect(outputName(monitor)).toBe("24G1WG4");
    expect(outputName({ ...monitor, name: "Speakers" })).toBe("Speakers");
  });

  it("finds the default", () => {
    expect(currentOutput(audio)?.id).toBe("sp");
    expect(currentOutput(null)).toBeNull();
  });

  it("flips between the labelled pair", () => {
    expect(nextOutput(audio)?.id).toBe("hp");

    const onHeadphones = {
      ...audio,
      outputs: [{ ...speakers, isDefault: false }, { ...headphones, isDefault: true }, monitor],
    };
    expect(nextOutput(onHeadphones)?.id).toBe("sp");
  });

  it("goes to the first of the pair from an unlabelled output", () => {
    const onMonitor = {
      ...audio,
      outputs: [{ ...speakers, isDefault: false }, headphones, { ...monitor, isDefault: true }],
    };
    expect(nextOutput(onMonitor)?.id).toBe("sp");
  });

  it("cycles through every output when nothing is labelled", () => {
    const unlabelled = {
      ...audio,
      outputs: audio.outputs.map((o) => ({ ...o, label: null })),
    };
    expect(nextOutput(unlabelled)?.id).toBe("hp");
  });

  it("has nowhere to go with one output", () => {
    expect(nextOutput({ ...audio, outputs: [speakers] })).toBeNull();
    expect(nextOutput(null)).toBeNull();
  });
});

describe("chooseNowPlaying", () => {
  const paused = { ...media, isPlaying: false };
  const spotifyOnPc = { ...media, isSpotify: true };

  it("shows another app while it plays and Spotify doesn't", () => {
    expect(chooseNowPlaying(media, true, false)).toBe("pc");
    expect(chooseNowPlaying(media, false, false)).toBe("pc");
  });

  it("keeps Spotify's rich player while Spotify plays", () => {
    expect(chooseNowPlaying(media, true, true)).toBe("spotify");
    expect(chooseNowPlaying(spotifyOnPc, true, false)).toBe("spotify");
  });

  it("shows a paused app only when Spotify has nothing", () => {
    expect(chooseNowPlaying(paused, true, false)).toBe("spotify");
    expect(chooseNowPlaying(paused, false, false)).toBe("pc");
  });

  it("shows nothing with nothing anywhere", () => {
    expect(chooseNowPlaying(null, false, false)).toBeNull();
    expect(chooseNowPlaying(spotifyOnPc, false, false)).toBeNull();
  });
});
