import { useEffect, useRef } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { useAuth } from "../hooks/useAuth";
import * as authService from "../services/authService";
import { LoadingSpinner } from "../components/LoadingSpinner";
import { ErrorMessage } from "../components/ErrorMessage";

/**
 * Callback page that handles the Spotify OAuth redirect.
 * Extracts the authorization code from the URL and exchanges it for a session.
 */
export function CallbackPage() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { checkSession, error } = useAuth();
  const hasExchanged = useRef(false);
  const errorMessage = useRef<string | null>(null);

  useEffect(() => {
    // Prevent double-exchange in StrictMode
    if (hasExchanged.current) return;

    const code = searchParams.get("code");
    const spotifyError = searchParams.get("error");

    if (spotifyError) {
      errorMessage.current = `Spotify authorization denied: ${spotifyError}`;
      return;
    }

    if (!code) {
      errorMessage.current = "No authorization code received from Spotify.";
      return;
    }

    hasExchanged.current = true;

    authService
      .handleCallback(code)
      .then(async () => {
        // Re-check session to load full user profile into context.
        await checkSession();
        navigate("/", { replace: true });
      })
      .catch((err) => {
        errorMessage.current =
          err instanceof Error ? err.message : "Authentication failed.";
        // Force a re-render to show the error
        hasExchanged.current = false;
      });
  }, [searchParams, checkSession, navigate]);

  const displayError = errorMessage.current || error;

  if (displayError) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-gray-900">
        <ErrorMessage
          message={displayError}
          onRetry={() => navigate("/", { replace: true })}
        />
      </div>
    );
  }

  return <LoadingSpinner message="Authenticating with Spotify..." />;
}
