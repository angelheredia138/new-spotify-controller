import { useCallback, useEffect, useState } from "react";
import { X } from "lucide-react";
import type { DiscordMessageMedia, DiscordNotification } from "../../models/discord";
import { TOAST_LEAVE_MS, splitCustomEmoji, toastDuration, toastText } from "../../utils/discordNotifications";
import { DiscordAvatar } from "./DiscordAvatar";

/** Props for the MessageToast component. */
export interface MessageToastProps {
  notification: DiscordNotification;
  /**
   * An older toast under the newest: one line of text and a small picture, so a stack
   * of them fits a small screen. The picture still plays.
   */
  isCompact?: boolean;
  /** Removes the toast, once it has faded out. */
  onDismiss: (id: string) => void;
}

/**
 * One Discord message as a toast: who, where, what they wrote, and the first image, GIF
 * or video in it, playing. A thin bar counts down to it going away; tapping it sends it
 * away sooner. Either way it fades and folds away, and the toasts below slide up.
 */
export function MessageToast({ notification, isCompact = false, onDismiss }: MessageToastProps) {
  const { id, author, title, media } = notification;
  const duration = toastDuration(notification);
  const text = toastText(notification);
  const [first, ...rest] = media;

  // Revealing a spoiler restarts the countdown, so there is time to look at it.
  const [revealed, setRevealed] = useState(false);
  const [leaving, setLeaving] = useState(false);
  const leave = useCallback(() => setLeaving(true), []);

  useEffect(() => {
    if (leaving) {
      const timer = setTimeout(() => onDismiss(id), TOAST_LEAVE_MS);
      return () => clearTimeout(timer);
    }

    const timer = setTimeout(leave, duration);
    return () => clearTimeout(timer);
  }, [id, duration, revealed, leaving, leave, onDismiss]);

  return (
    // The shell folds to zero height as it leaves; the gap below the toast is inside it,
    // so the stack closes up smoothly instead of jumping.
    <div className={`toast-shell ${leaving ? "toast-leave" : ""}`}>
      <div className="pb-2">
        <div className="toast-in w-80 overflow-hidden rounded-xl border border-gray-700 bg-black/85 shadow-lg">
          <div className="flex cursor-pointer gap-2.5 p-2.5" onClick={leave}>
            <DiscordAvatar user={author} sizeClassName="h-9 w-9 text-sm" />

            <div className="min-w-0 flex-1">
              <div className="flex items-start gap-1">
                <p className="min-w-0 flex-1 truncate pt-0.5 text-sm font-semibold text-white">{title}</p>
                <button
                  onClick={(e) => {
                    e.stopPropagation();
                    leave();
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
                  <ToastText text={text} />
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
            style={{ animationDuration: `${duration}ms`, animationPlayState: leaving ? "paused" : "running" }}
            aria-hidden="true"
          />
        </div>
      </div>
    </div>
  );
}

/** The message text, with Discord's custom emoji drawn as their images. */
function ToastText({ text }: { text: string }) {
  return (
    <>
      {splitCustomEmoji(text).map((part, i) =>
        "text" in part ? (
          <span key={i}>{part.text}</span>
        ) : (
          <img
            key={i}
            src={part.emoji.url}
            alt={`:${part.emoji.name}:`}
            title={`:${part.emoji.name}:`}
            className="inline-block h-5 w-5 object-contain align-text-bottom"
            draggable={false}
          />
        ),
      )}
    </>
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
 * Mutes a video and starts it. React may set `src` before `muted`, and Chromium refuses
 * to autoplay a video that wasn't muted when it loaded: the toast then showed only the
 * still poster, so GIFs didn't move (2026-12-02).
 */
function startMuted(video: HTMLVideoElement | null) {
  if (video) {
    video.muted = true;
    video.play().catch(() => {
      // Can't play: the poster stays, and onError falls back to the still.
    });
  }
}

/**
 * The picture. Animated GIFs play as images; Tenor, Klipy and Giphy GIFs (MP4s) and
 * videos loop silently, the way Discord shows them. A video that won't play falls back
 * to its still, and anything that won't load at all is left out.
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
          ref={startMuted}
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
