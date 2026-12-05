import type { MissedText } from "../models/phone";

/** One sender's missed texts, as the list shows them. */
export interface MissedSender {
  /** Stable key: the sender's name. */
  key: string;
  title: string;
  photoUrl: string | null;
  /** Their texts, oldest first, as in a conversation. */
  texts: MissedText[];
  /** When the newest arrived (ISO 8601). */
  latestAt: string;
}

/**
 * Groups missed texts by who sent them, the sender with the newest text first.
 * Grouped by name rather than notification id, since iOS may hand out fresh ids after
 * the phone reconnects.
 */
export function groupMissedTexts(missed: MissedText[]): MissedSender[] {
  const bySender = new Map<string, MissedSender>();

  for (const text of missed) {
    const key = text.title;
    const sender = bySender.get(key);
    if (sender) {
      sender.texts.push(text);
      if (text.receivedAt > sender.latestAt) sender.latestAt = text.receivedAt;
      if (text.photoUrl) sender.photoUrl = text.photoUrl;
    } else {
      bySender.set(key, {
        key,
        title: text.title,
        photoUrl: text.photoUrl,
        texts: [text],
        latestAt: text.receivedAt,
      });
    }
  }

  for (const sender of bySender.values()) {
    sender.texts.sort((a, b) => a.receivedAt.localeCompare(b.receivedAt));
  }

  return [...bySender.values()].sort((a, b) => b.latestAt.localeCompare(a.latestAt));
}

/** "now", "5m ago", "3h ago" or "1d ago": how long ago a text arrived. */
export function formatAgo(receivedAt: string, now: Date): string {
  const minutes = Math.floor((now.getTime() - new Date(receivedAt).getTime()) / 60_000);
  if (minutes < 1) return "now";
  if (minutes < 60) return `${minutes}m ago`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours}h ago`;
  return `${Math.floor(hours / 24)}d ago`;
}

/** The badge's text: the count, capped so the pill stays small. */
export function badgeCount(count: number): string {
  return count > 99 ? "99+" : String(count);
}
