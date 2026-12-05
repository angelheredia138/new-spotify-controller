// Models for iPhone notifications relayed over Bluetooth.

/** A notification from the phone. */
export interface PhoneNotification {
  /** The phone's id for it; a later dismissal names the same id. */
  id: number;
  /** The iOS bundle id, e.g. "com.apple.MobileSMS". */
  appId: string;
  /** The app's display name, e.g. "Messages". */
  appName: string;
  /** For a text, who sent it. */
  title: string;
  /** For a text, what it says. */
  body: string;
  /** When the Pi received it (ISO 8601). */
  receivedAt: string;
  /** The sender's contact photo on the Pi (an API path), or null to draw initials. */
  photoUrl: string | null;
}

/** One message on the phone event stream. */
export type PhoneEvent =
  | { type: "show"; notification: PhoneNotification; id: number }
  | { type: "dismiss"; notification: null; id: number };
