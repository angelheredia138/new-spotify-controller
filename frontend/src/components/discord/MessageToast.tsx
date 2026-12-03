import { useEffect, useState } from "react";
import { X } from "lucide-react";
import type { DiscordMessageMedia, DiscordNotification } from "../../models/discord";
import { toastDuration, toastText } from "../../utils/discordNotifications";
import { DiscordAvatar } from "./DiscordAvatar";

/** Props for the MessageToast component. */
export interface MessageToastProps {
  notification: DiscordNotification;
  /**
   * An older toast under the newest: one line of text and a small picture, so a stack
   * of them fits a small screen. The picture still plays.
   */
  isCompact?: boolean;
  /** Takes the toast away: on tap, on the close button, or when its time is up. */
  onDismiss: (id: string) => void;
}

/**
 * One Discord message as a toast: who, where, what they wrote, and the first image, GIF
 * or video in it, playing. A thin bar counts down to it going away; tapping it sends it
 * away sooner.
 */
export function MessageToast({ notification, isCompact = false, onDismiss }: MessageToastProps) {
  const { id, author, title, media } = notification;
  const duration = toastDuration(notification);
  const text = toastText(notification);
  const [first, ...rest] = media;

  // Revealing a spoiler restarts the countdown, so there is time to look at it.
  const [revealed, setRevealed] = useState(false);

  useEffect(() => {
    const timer = setTimeout(() => onDismiss(id), duration);
    return () => clearTimeout(timer);
  }, [id, duration, revealed, onDismiss]);

  return (
    <div
      className="toast-in w-80 overflow-hidden rounded-xl border border-gray-700 bg-black/80 shadow-lg backdrop-blur-md"
    >
      <div className="flex cursor-pointer gap-2.5 p-2.5" onClick={() => onDismiss(id)}>
        <DiscordAvatar user={author} sizeClassName="h-9 w-9 text-sm" />

        <div className="min-w-0 flex-1">
          <div className="flex items-start gap-1">
            <p className="min-w-0 flex-1 truncate pt-0.5 text-sm font-semibold text-white">{title}</p>
            <button
              onClick={(e) => {
                e.stopPropagation();
                onDismiss(id);
              }}
              className="-mr-1 -mt-1 flex h-7 w-7 shrink-0 items-center justify-center rounded-full text-gray-400 transition-colors hover:bg-white/10 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500"
              aria-label="Dismiss message"
            >
              <X className="h-4 w-4" />
            </button>
          </div>

          {text && (
            <p
              className={`${isCompact ? "line-clamp-1" : "line-clamp-3"} whitespace-pre-line wrap-break-word text-sm text-gray-200`}
            >
              {text}
            </p>
          )}

          {first && (
            <div className={`relative w-fit max-w-full ${isCompact ? "mt-1.5" : "mt-2"}`}>
              <ToastMedia
                key={first.url}
                media={first}
                sizeClassName={isCompact ? "max-h-12" : "max-h-40"}
                isRevealed={revealed}
                onReveal={() => setRevealed(true)}
              />
              {!isCompact && rest.length > 0 && (
                <span className="pointer-events-none absolute bottom-1.5 right-1.5 rounded-full bg-black/70 px-2 py-0.5 text-xs font-semibold text-white">
                  +{rest.length}
                </span>
              )}
            </div>
          )}
        </div>
      </div>

      <div
        key={revealed ? "revealed" : "hidden"}
        className="toast-countdown h-0.5 bg-[#5865f2]"
        style={{ animationDuration: `${duration}ms` }}
        aria-hidden="true"
      />
    </div>
  );
}

/** Props for the ToastMedia component. */
interface ToastMediaProps {
  media: DiscordMessageMedia;
  /** The height cap, e.g. "max-h-40". */
  sizeClassName: string;
  isRevealed: boolean;
  onReveal: () => void;
}

/**
 * The picture. Animated GIFs play as images; Tenor and Giphy GIFs (MP4s) and videos loop
 * silently, the way Discord shows them. A video that won't play falls back to its still,
 * and anything that won't load at all is left out.
 */
function ToastMedia({ media, sizeClassName, isRevealed, onReveal }: ToastMediaProps) {
  const [videoFailed, setVideoFailed] = useState(false);
  const [imageFailed, setImageFailed] = useState(false);

  const hidden = media.isSpoiler && !isRevealed;
  const className = `block ${sizeClassName} w-auto max-w-full rounded-lg bg-white/5 object-contain ${hidden ? "blur-xl" : ""}`;
  const aspect = media.width && media.height ? `${media.width} / ${media.height}` : undefined;

  const stillUrl = media.kind === "video" ? media.posterUrl : media.url;
  const playVideo = media.kind === "video" && !videoFailed;
  if (!playVideo && (!stillUrl || imageFailed)) {
    return null;
  }

  return (
    <div className="relative overflow-hidden rounded-lg">
      {playVideo ? (
        <video
          src={media.url}
          poster={media.posterUrl ?? undefined}
          className={className}
          style={{ aspectRatio: aspect }}
          autoPlay
          loop
          muted
          playsInline
          disablePictureInPicture
          onError={() => setVideoFailed(true)}
        />
      ) : (
        <img
          src={stillUrl ?? undefined}
          alt=""
          className={className}
          style={{ aspectRatio: aspect }}
          draggable={false}
          onError={() => setImageFailed(true)}
        />
      )}

      {hidden && (
        <button
          onClick={(e) => {
            e.stopPropagation();
            onReveal();
          }}
          className="absolute inset-0 flex items-center justify-center bg-black/30 focus:outline-none focus:ring-2 focus:ring-inset focus:ring-green-500"
          aria-label="Show spoiler"
        >
          <span className="rounded-full bg-black/80 px-3 py-1 text-xs font-bold uppercase tracking-wide text-white">
            Spoiler
          </span>
        </button>
      )}
    </div>
  );
}
