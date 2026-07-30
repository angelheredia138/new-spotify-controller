import {
  createContext,
  useContext,
  useReducer,
  useEffect,
  useCallback,
  type ReactNode,
} from "react";
import type { SpotifyUserProfile } from "../models/auth";
import * as authService from "../services/authService";
import { ApiError } from "../services/apiError";

/** The shape of the auth state managed by the context. */
interface AuthState {
  isAuthenticated: boolean;
  user: SpotifyUserProfile | null;
  isLoading: boolean;
  error: string | null;
}

/** Discriminated union action type tags for the auth reducer. */
export const AuthActionType = {
  AuthStart: "AUTH_START",
  AuthSuccess: "AUTH_SUCCESS",
  AuthFailure: "AUTH_FAILURE",
  AuthCheckFailed: "AUTH_CHECK_FAILED",
  Logout: "LOGOUT",
  ClearError: "CLEAR_ERROR",
} as const;

/** Actions that can be dispatched to update auth state. */
type AuthAction =
  | { type: typeof AuthActionType.AuthStart }
  | { type: typeof AuthActionType.AuthSuccess; user: SpotifyUserProfile }
  | { type: typeof AuthActionType.AuthFailure; error: string }
  | {
      type: typeof AuthActionType.AuthCheckFailed;
      /** True only for a 401 — the one response that proves the session is gone. */
      sessionGone: boolean;
      error: string;
    }
  | { type: typeof AuthActionType.Logout }
  | { type: typeof AuthActionType.ClearError };

/** The methods and state exposed by the AuthContext. */
interface AuthContextValue extends AuthState {
  login: () => Promise<void>;
  logout: () => Promise<void>;
  checkSession: () => Promise<void>;
  clearError: () => void;
}

const initialState: AuthState = {
  isAuthenticated: false,
  user: null,
  isLoading: true,
  error: null,
};

function authReducer(state: AuthState, action: AuthAction): AuthState {
  switch (action.type) {
    case AuthActionType.AuthStart:
      return { ...state, isLoading: true, error: null };
    case AuthActionType.AuthSuccess:
      return {
        isAuthenticated: true,
        user: action.user,
        isLoading: false,
        error: null,
      };
    case AuthActionType.AuthFailure:
      return {
        isAuthenticated: false,
        user: null,
        isLoading: false,
        error: action.error,
      };
    case AuthActionType.AuthCheckFailed:
      if (action.sessionGone) {
        return { isAuthenticated: false, user: null, isLoading: false, error: null };
      }

      // The check could not be completed — the backend is down, the Wi-Fi dropped,
      // Spotify is unreachable. None of that is proof the session ended, so a user
      // who is already logged in stays logged in.
      if (state.isAuthenticated) {
        return { ...state, isLoading: false };
      }

      // Nothing to preserve: this was the first check and it failed.
      return {
        isAuthenticated: false,
        user: null,
        isLoading: false,
        error: action.error,
      };
    case AuthActionType.Logout:
      return {
        isAuthenticated: false,
        user: null,
        isLoading: false,
        error: null,
      };
    case AuthActionType.ClearError:
      return { ...state, error: null };
    default:
      return state;
  }
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined);

/** Props for the AuthProvider component. */
interface AuthProviderProps {
  children: ReactNode;
}

/**
 * Provides authentication state and actions to the component tree.
 * On mount, checks for an existing session via GET /api/auth/me.
 */
export function AuthProvider({ children }: AuthProviderProps) {
  const [state, dispatch] = useReducer(authReducer, initialState);

  const checkSession = useCallback(async () => {
    dispatch({ type: AuthActionType.AuthStart });
    try {
      const user = await authService.getMe();
      dispatch({ type: AuthActionType.AuthSuccess, user });
    } catch (err) {
      // Whether this ends the session depends on state the reducer already holds,
      // so report what happened and let it decide.
      dispatch({
        type: AuthActionType.AuthCheckFailed,
        sessionGone: err instanceof ApiError && err.status === 401,
        error:
          err instanceof ApiError
            ? err.message
            : "Could not reach the server. Retrying shortly.",
      });
    }
  }, []);

  const login = useCallback(async () => {
    try {
      const { url } = await authService.getLoginUrl();
      window.location.href = url;
    } catch {
      dispatch({
        type: AuthActionType.AuthFailure,
        error: "Failed to initiate login. Is the backend running?",
      });
    }
  }, []);

  const logout = useCallback(async () => {
    try {
      await authService.logout();
    } catch {
      // Even if the backend call fails, clear local state.
    }
    dispatch({ type: AuthActionType.Logout });
  }, []);

  const clearError = useCallback(() => {
    dispatch({ type: AuthActionType.ClearError });
  }, []);

  // Check for existing session on mount.
  useEffect(() => {
    checkSession();
  }, [checkSession]);

  const value: AuthContextValue = {
    ...state,
    login,
    logout,
    checkSession,
    clearError,
  };

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

/**
 * Custom hook to access the auth context. Must be used within an AuthProvider.
 */
export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (context === undefined) {
    throw new Error("useAuth must be used within an AuthProvider");
  }
  return context;
}
