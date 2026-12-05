import { useState } from "react";
import { avatarColor, initialsFor } from "../../utils/avatar";

/** A contact's round photo, or their coloured initials if it won't load. */
export function ContactAvatar({ name, src, size = 44 }: { name: string; src: string; size?: number }) {
  const [failed, setFailed] = useState(false);

  if (failed) {
    return (
      <div
        className="flex shrink-0 items-center justify-center rounded-full font-semibold text-white"
        style={{ width: size, height: size, backgroundColor: avatarColor(name) }}
        aria-hidden
      >
        {initialsFor(name)}
      </div>
    );
  }

  return (
    <img
      src={src}
      alt=""
      className="shrink-0 rounded-full object-cover"
      style={{ width: size, height: size }}
      onError={() => setFailed(true)}
      draggable={false}
    />
  );
}
