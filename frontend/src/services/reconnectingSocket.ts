/** First and longest delay between reconnect attempts. */
const RECONNECT_INITIAL_MS = 1_000;
const RECONNECT_MAX_MS = 30_000;

const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

/**
 * A WebSocket URL for an API path: the API base with http(s) swapped for ws(s), or the
 * page's own origin when the API is same-origin.
 */
export function socketUrl(path: string): string {
  const base = API_BASE || window.location.origin;
  return `${base.replace(/^http/, "ws")}${path}`;
}

/** Callbacks for {@link openReconnectingSocket}. */
export interface ReconnectingSocketHandlers<T> {
  /** A message arrived and parsed as JSON. */
  onMessage: (message: T) => void;
  /** The socket opened (true) or closed (false). */
  onConnectionChange?: (connected: boolean) => void;
}

/**
 * Opens a one-way JSON event stream and keeps it open: reconnects with jittered backoff
 * after every close, unconditionally. Nothing about the believed state may stop
 * reconnection — that is the audit's P0-2 lesson, where a "known idle" state silently
 * ended all updates.
 *
 * @returns a function that closes the stream and stops reconnecting.
 */
export function openReconnectingSocket<T>(
  url: string,
  handlers: ReconnectingSocketHandlers<T>,
): () => void {
  let socket: WebSocket | null = null;
  let retryTimer: ReturnType<typeof setTimeout> | null = null;
  let delay = RECONNECT_INITIAL_MS;
  let stopped = false;

  const scheduleReconnect = () => {
    if (stopped) return;
    const jittered = delay + Math.random() * delay * 0.25;
    retryTimer = setTimeout(open, jittered);
    delay = Math.min(delay * 2, RECONNECT_MAX_MS);
  };

  function open() {
    if (stopped) return;
    socket = new WebSocket(url);

    socket.onopen = () => {
      delay = RECONNECT_INITIAL_MS;
      handlers.onConnectionChange?.(true);
    };

    socket.onmessage = (event: MessageEvent<string>) => {
      let message: T;
      try {
        message = JSON.parse(event.data) as T;
      } catch {
        // A malformed message is not worth tearing down the stream for.
        return;
      }
      handlers.onMessage(message);
    };

    socket.onclose = () => {
      socket = null;
      handlers.onConnectionChange?.(false);
      scheduleReconnect();
    };
  }

  open();

  return () => {
    stopped = true;
    if (retryTimer) clearTimeout(retryTimer);
    if (socket) {
      socket.onclose = null;
      socket.close();
    }
  };
}
