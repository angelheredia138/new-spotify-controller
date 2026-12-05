import type { PhoneEvent } from "../models/phone";
import { openReconnectingSocket, socketUrl } from "./reconnectingSocket";

/**
 * Opens the phone event stream and keeps it open, reconnecting after every close.
 * Nothing is replayed on (re)connect, so a dropped connection never repeats a popup.
 *
 * @returns a function that closes the stream and stops reconnecting.
 */
export function connectPhoneEvents(onEvent: (event: PhoneEvent) => void): () => void {
  return openReconnectingSocket<PhoneEvent>(socketUrl("/api/phone/events"), {
    onMessage: onEvent,
  });
}
