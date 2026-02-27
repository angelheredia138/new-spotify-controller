/** Matches backend LoginUrlResponse */
export interface LoginUrlResponse {
  url: string;
}

/** Matches backend SessionInfo */
export interface SessionInfo {
  isAuthenticated: boolean;
  displayName: string | null;
}

/** Matches backend SpotifyUserProfile */
export interface SpotifyUserProfile {
  displayName: string;
  email: string;
  imageUrl: string | null;
  spotifyId: string;
}

/** Matches backend AuthCallbackRequest */
export interface AuthCallbackRequest {
  code: string;
}

/** Generic API error shape */
export interface ApiError {
  error: string;
}
