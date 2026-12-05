import { usePhone } from "../../hooks/usePhone";
import { PhoneToast } from "./PhoneToast";

/**
 * Texts from the paired iPhone, as popups at the top centre of every screen, newest
 * first. Rendered once for the whole app; the stream behind them is open only while
 * logged in.
 */
export function PhoneToasts() {
  const { toasts, removeToast } = usePhone();

  if (toasts.length === 0) {
    return null;
  }

  return (
    <div
      className="pointer-events-none fixed left-1/2 top-4 z-40 w-104 max-w-[calc(100vw-2rem)] -translate-x-1/2"
      aria-live="polite"
    >
      <div className="pointer-events-auto flex flex-col">
        {/* Keyed by arrival too: when the phone updates a notification (more texts in
            the same conversation), its popup starts over rather than inheriting a
            half-run countdown or a leave already in progress. */}
        {toasts.map((t) => (
          <PhoneToast
            key={`${t.notification.id}:${t.notification.receivedAt}`}
            toast={t}
            onRemove={removeToast}
          />
        ))}
      </div>
    </div>
  );
}
