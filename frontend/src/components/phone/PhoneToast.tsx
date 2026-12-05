import { useCallback, useEffect, useState } from "react";
import { MessageCircle, User, X } from "lucide-react";
import type { PhoneNotification } from "../../models/phone";
import { avatarColor, initialsFor } from "../../utils/avatar";
import type { PhoneToast as PhoneToastModel } from "../../utils/phoneToasts";
import { phoneToastDuration } from "../../utils/phoneToasts";
import { TOAST_LEAVE_MS } from "../../utils/discordNotifications";

/** Messages' own green. */
const MESSAGES_GREEN = "#34c759";

const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/**
 * Who sent it: their contact photo from the Pi, or coloured initials as iOS draws for
 * contacts without one, or a person icon for a bare number. A small Messages badge sits
 * on the corner. A photo that fails to load falls back to the initials.
 */
function SenderAvatar({ notification }: { notification: PhoneNotification }) {
  const [photoFailed, setPhotoFailed] = useState(false);
  const name = notification.title;
  const initials = initialsFor(name);
  const showPhoto = notification.photoUrl !== null && !photoFailed;

  return (
    <div className="relative h-11 w-11 shrink-0" aria-hidden="true">
      {showPhoto ? (
        <img
          src={`${API_BASE}${notification.photoUrl}`}
          alt=""
          className="h-11 w-11 rounded-full object-cover"
          onError={() => setPhotoFailed(true)}
          draggable={false}
        />
      ) : (
        <div
          className="flex h-11 w-11 items-center justify-center rounded-full text-lg font-semibold text-white"
          style={{ backgroundColor: initials ? avatarColor(name) : "#6b7280" }}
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

/** Props for the PhoneToast component. */
interface PhoneToastProps {
  toast: PhoneToastModel;
  /** Removes the popup, once it has finished leaving. */
  onRemove: (id: number) => void;
}

/**
 * One text from the phone: who sent it and what it says. A thin bar counts down to it
 * going away; tapping sends it away sooner, and reading the text on the phone sends it
 * away at once. It fades and folds as it leaves, like the Discord toasts.
 */
export function PhoneToast({ toast, onRemove }: PhoneToastProps) {
  const { notification, dismissedByPhone } = toast;
  const duration = phoneToastDuration(notification.body);

  const [leaving, setLeaving] = useState(false);
  const leave = useCallback(() => setLeaving(true), []);
  const isLeaving = leaving || dismissedByPhone;

  useEffect(() => {
    if (isLeaving) {
      const timer = setTimeout(() => onRemove(notification.id), TOAST_LEAVE_MS);
      return () => clearTimeout(timer);
    }

    const timer = setTimeout(leave, duration);
    return () => clearTimeout(timer);
  }, [notification.id, duration, isLeaving, leave, onRemove]);

  return (
    <div className={`toast-shell ${isLeaving ? "toast-leave" : ""}`}>
      <div className="pb-2">
        <div className="toast-in overflow-hidden rounded-2xl border border-gray-700 bg-black/90 shadow-2xl">
          <div className="flex cursor-pointer gap-3 p-3" onClick={leave}>
            <SenderAvatar notification={notification} />

            <div className="min-w-0 flex-1">
              <div className="flex items-start gap-2">
                <p className="min-w-0 flex-1 truncate text-base font-semibold text-white">
                  {notification.title || notification.appName}
                </p>
                <span className="shrink-0 pt-0.5 text-xs text-gray-500">{notification.appName}</span>
                <button
                  onClick={(e) => {
                    e.stopPropagation();
                    leave();
                  }}
                  className="-mr-1 -mt-1 flex h-7 w-7 shrink-0 items-center justify-center rounded-full text-gray-400 transition-colors hover:bg-white/10 hover:text-white focus:outline-none focus:ring-2 focus:ring-green-500"
                  aria-label="Dismiss text"
                >
                  <X className="h-4 w-4" />
                </button>
              </div>

              {notification.body && (
                <p className="line-clamp-3 whitespace-pre-line wrap-break-word text-sm text-gray-200">
                  {notification.body}
                </p>
              )}
            </div>
          </div>

          <div
            className="toast-countdown h-0.5"
            style={{
              backgroundColor: MESSAGES_GREEN,
              animationDuration: `${duration}ms`,
              animationPlayState: isLeaving ? "paused" : "running",
            }}
            aria-hidden="true"
          />
        </div>
      </div>
    </div>
  );
}
