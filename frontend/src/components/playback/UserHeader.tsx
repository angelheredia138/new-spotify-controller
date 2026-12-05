import { Link } from "react-router-dom";
import { useAuth } from "../../hooks/useAuth";
import { House, LogOut } from "lucide-react";

/**
 * Displays a Home button, the authenticated user's profile image, display name,
 * and a logout button in the top-right corner of the playback page.
 */
export function UserHeader() {
  const { user, logout } = useAuth();

  return (
    <div className="absolute right-4 top-4 flex items-center gap-3">
      <Link
        to="/"
        className="mr-2 flex items-center gap-2 rounded-full bg-white/10 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-white/20 focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label="Home"
      >
        <House className="h-5 w-5" />
        Home
      </Link>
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
        className="rounded-full p-2 text-gray-400 transition-colors hover:bg-gray-800 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black"
        aria-label="Logout"
      >
        <LogOut className="h-4 w-4" />
      </button>
    </div>
  );
}
