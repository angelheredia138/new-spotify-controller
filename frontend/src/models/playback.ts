// Models related to Spotify playback state and controls.

export interface CurrentTrack {
  title: string;
  artist: string;
  albumImageUrl: string | null;
  artistImageUrl: string | null;
  progressMs: number;
  durationMs: number;
  trackId: string;
}

export interface PlaybackState {
  isPlaying: boolean;
  shuffleState: boolean;
  repeatState: string;
  progressMs: number;
  durationMs: number;
  device: Device | null;
}

export interface Device {
  id: string | null;
  name: string;
  type: string;
  isActive: boolean;
  volumePercent: number;
}

export interface DeviceList {
  devices: Device[];
}

export interface ShuffleToggleResult {
  newShuffleState: boolean;
}
