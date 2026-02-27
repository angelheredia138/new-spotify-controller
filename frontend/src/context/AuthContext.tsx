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

/** The shape of the auth state managed by the context. */
interface AuthState {
  isAuthenticated: boolean;
  user: SpotifyUserProfile | null;
  isLoading: boolean;
  error: string | null;
}

/** Actions that can be dispatched to update auth state. */
type AuthAction =
  | { type: "AUTH_START" }
  | { type: "AUTH_SUCCESS"; user: SpotifyUserProfile }
  | { type: "AUTH_FAILURE"; error: string }
  | { type: "LOGOUT" }
  | { type: "CLEAR_ERROR" };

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
  isLoading: true, // Start loading to check existing session
  error: null,
};

function authReducer(state: AuthState, action: AuthAction): AuthState {
  switch (action.type) {
    case "AUTH_START":
      return { ...state, isLoading: true, error: null };
    case "AUTH_SUCCESS":
      return {
        isAuthenticated: true,
        user: action.user,
        isLoading: false,
        error: null,
      };
    case "AUTH_FAILURE":
      return {
        isAuthenticated: false,
        user: null,
        isLoading: false,
        error: action.error,
      };
    case "LOGOUT":
      return {
        isAuthenticated: false,
        user: null,
        isLoading: false,
        error: null,
      };
    case "CLEAR_ERROR":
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
    dispatch({ type: "AUTH_START" });
    try {
      const user = await authService.getMe();
      dispatch({ type: "AUTH_SUCCESS", user });
    } catch {
      dispatch({ type: "AUTH_FAILURE", error: "" });
    }
  }, []);

  const login = useCallback(async () => {
    try {
      const { url } = await authService.getLoginUrl();
      window.location.href = url;
    } catch {
      dispatch({
        type: "AUTH_FAILURE",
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
    dispatch({ type: "LOGOUT" });
  }, []);

  const clearError = useCallback(() => {
    dispatch({ type: "CLEAR_ERROR" });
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
