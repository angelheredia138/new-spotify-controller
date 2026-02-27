// Models related to authentication and user session management.
export interface LoginUrlResponse {
  url: string;
}

export interface SessionInfo {
  isAuthenticated: boolean;
  displayName: string | null;
}

export interface SpotifyUserProfile {
  displayName: string;
  email: string;
  imageUrl: string | null;
  spotifyId: string;
}

export interface AuthCallbackRequest {
  code: string;
}

export interface ApiError {
  error: string;
}
