import { useAuth } from "../hooks/useAuth";

/**
 * Authenticated home page placeholder.
 * Shows the user's display name/profile image and a logout button.
 * Will be replaced with the PlaybackPage in a future feature.
 */
export function HomePage() {
  const { user, logout } = useAuth();

  return (
    <div className="flex min-h-screen flex-col bg-gray-900">
      {/* Header bar */}
      <header className="flex items-center justify-between border-b border-gray-800 px-6 py-4">
        <h1 className="text-xl font-bold text-white">Spotify Controller</h1>
        <div className="flex items-center gap-4">
          {user?.imageUrl && (
            <img
              src={user.imageUrl}
              alt={user.displayName}
              className="h-8 w-8 rounded-full"
            />
          )}
          <span className="text-sm text-gray-300">{user?.displayName}</span>
          <button
            onClick={logout}
            className="rounded bg-gray-700 px-3 py-1.5 text-sm text-gray-300 transition-colors hover:bg-gray-600"
          >
            Logout
          </button>
        </div>
      </header>

      {/* Main content placeholder */}
      <main className="flex flex-1 items-center justify-center">
        <div className="text-center">
          <p className="mb-2 text-2xl font-semibold text-white">
            Welcome, {user?.displayName}!
          </p>
          <p className="text-gray-400">
            Playback controls will appear here in a future update.
          </p>
        </div>
      </main>
    </div>
  );
}
