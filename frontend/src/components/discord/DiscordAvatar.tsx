import { useState } from "react";
import type { DiscordUser } from "../../models/discord";

/** Props for the DiscordAvatar component. */
export interface DiscordAvatarProps {
  /** Whose avatar. */
  user: DiscordUser;
  /** Tailwind size classes, e.g. "h-12 w-12". */
  sizeClassName?: string;
  /** Draws the speaking ring. */
  isSpeaking?: boolean;
}

/**
 * A round Discord avatar, with a green ring while the person is speaking. Falls back to
 * their initial when there is no image or it fails to load — a blank circle tells the
 * user nothing about who is calling.
 */
export function DiscordAvatar({ user, sizeClassName = "h-12 w-12", isSpeaking = false }: DiscordAvatarProps) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null);
  const showImage = user.avatarUrl !== null && user.avatarUrl !== failedUrl;

  const ring = isSpeaking
    ? "ring-[3px] ring-spotify-green ring-offset-2 ring-offset-black"
    : "ring-[3px] ring-transparent ring-offset-2 ring-offset-transparent";

  return (
    <div className={`${sizeClassName} shrink-0 rounded-full transition-shadow duration-150 ${ring}`}>
      {showImage ? (
        <img
          src={user.avatarUrl ?? undefined}
          alt=""
          className="h-full w-full rounded-full object-cover"
          draggable={false}
          onError={() => setFailedUrl(user.avatarUrl)}
        />
      ) : (
        <div className="flex h-full w-full items-center justify-center rounded-full bg-indigo-600 font-semibold text-white">
          {user.displayName.slice(0, 1).toUpperCase()}
        </div>
      )}
    </div>
  );
}
