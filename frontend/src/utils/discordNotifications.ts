import type { DiscordNotification } from "../models/discord";

/** At most this many toasts at once; a new one pushes the oldest out. */
export const MAX_TOASTS = 3;

/** How long a text-only toast stays up. */
export const TOAST_MS = 8_000;

/** How long a toast with an image, GIF or video stays up: there is more to look at. */
export const MEDIA_TOAST_MS = 12_000;

/** How many message IDs to remember as already shown. Far more than the backend keeps. */
const MAX_SEEN = 100;

/** Which message notifications are showing, and which have been shown before. */
export interface ToastFeed {
  /**
   * IDs already shown or already there when the kiosk started, most recent first. Null
   * until the first live state, which is the baseline: anything in it is old news.
   */
  seen: string[] | null;
  /** The toasts on screen, most recent first. */
  toasts: DiscordNotification[];
}

/** No baseline yet, nothing showing. */
export const emptyToastFeed: ToastFeed = { seen: null, toasts: [] };

/**
 * Folds a pushed notification list into the feed. Each message is shown once, by ID,
 * never by time, so the PC's and the kiosk's clocks don't have to agree.
 *
 * - No state (logged out): forget everything.
 * - No baseline yet: wait for live state, then remember what it holds without showing
 *   it. Stale state is skipped because a reconnecting agent's snapshot would otherwise
 *   replay its last few messages.
 * - Otherwise anything not seen before becomes a toast, including messages that arrived
 *   while the kiosk's stream was briefly down.
 *
 * Returns the same object when nothing changed, so a push that only moved a speaking
 * ring costs no re-render.
 */
export function updateToastFeed(
  feed: ToastFeed,
  notifications: DiscordNotification[] | null,
  isLive: boolean,
): ToastFeed {
  if (notifications === null) {
    return feed.seen === null && feed.toasts.length === 0 ? feed : emptyToastFeed;
  }

  if (feed.seen === null) {
    return isLive ? { seen: notifications.map((n) => n.id), toasts: [] } : feed;
  }

  const seen = new Set(feed.seen);
  const fresh = notifications.filter((n) => !seen.has(n.id));
  if (fresh.length === 0) {
    return feed;
  }

  return {
    seen: [...fresh.map((n) => n.id), ...feed.seen].slice(0, MAX_SEEN),
    toasts: [...fresh, ...feed.toasts].slice(0, MAX_TOASTS),
  };
}

/** Takes one toast off the screen. It stays seen. */
export function dismissToast(feed: ToastFeed, id: string): ToastFeed {
  return feed.toasts.some((t) => t.id === id)
    ? { ...feed, toasts: feed.toasts.filter((t) => t.id !== id) }
    : feed;
}

/** How long a toast stays up. */
export function toastDuration(notification: DiscordNotification): number {
  return notification.media.length > 0 ? MEDIA_TOAST_MS : TOAST_MS;
}

/**
 * The text to show. A message that is nothing but a link to the GIF or image it shows
 * (a Tenor GIF from Discord's picker, say) shows just the picture.
 */
export function toastText(notification: DiscordNotification): string {
  const body = notification.body.trim();
  const isBareLink = /^<?https?:\/\/\S+>?$/.test(body);
  return isBareLink && notification.media.length > 0 ? "" : body;
}
