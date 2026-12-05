import { useState } from "react";
import { MessageCircle, User } from "lucide-react";
import { avatarColor, initialsFor } from "../../utils/avatar";

/** Messages' own green. */
export const MESSAGES_GREEN = "#34c759";

const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/** Props for the SenderAvatar component. */
interface SenderAvatarProps {
  /** Who sent it. */
  name: string;
  /** Their contact photo on the Pi (an API path), or null to draw initials. */
  photoUrl: string | null;
}

/**
 * Who sent a text: their contact photo from the Pi, or coloured initials as iOS draws for
 * contacts without one, or a person icon for a bare number. A small Messages badge sits
 * on the corner. A photo that fails to load falls back to the initials.
 */
export function SenderAvatar({ name, photoUrl }: SenderAvatarProps) {
  const [photoFailed, setPhotoFailed] = useState(false);
  const initials = initialsFor(name);
  const showPhoto = photoUrl !== null && !photoFailed;

  return (
    <div className="relative h-11 w-11 shrink-0" aria-hidden="true">
      {showPhoto ? (
        <img
          src={`${API_BASE}${photoUrl}`}
          alt=""
          className="h-11 w-11 rounded-full object-cover"
          onError={() => setPhotoFailed(true)}
          draggable={false}
        />
      ) : (
        <div
          className="flex h-11 w-11 items-center justify-center rounded-full text-lg font-semibold text-white"
          style={{ backgroundColor: initials ? avatarColor(name) : "var(--color-gray-500)" }}
        >
          {initials || <User className="h-6 w-6" />}
        </div>
      )}

      <div
        className="absolute -bottom-0.5 -right-0.5 flex h-5 w-5 items-center justify-center rounded-md ring-2 ring-black"
        style={{ backgroundColor: MESSAGES_GREEN }}
      >
        <MessageCircle className="h-3 w-3 text-white" fill="currentColor" />
      </div>
    </div>
  );
}
