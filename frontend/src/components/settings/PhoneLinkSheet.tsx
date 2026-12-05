import { useEffect, useState } from "react";
import { X } from "lucide-react";
import * as settingsService from "../../services/settingsService";
import type { UploadLink } from "../../models/settings";

/** How often the contact list refreshes while the phone may be adding photos. */
const REFRESH_MS = 2500;

/**
 * A QR code for the phone's "add a contact photo" page. The link works while this is
 * open (ten minutes at most); closing it closes the link. New photos appear in the list
 * behind as they arrive.
 */
export function PhoneLinkSheet({ onChanged, onClose }: { onChanged: () => void; onClose: () => void }) {
  const [link, setLink] = useState<UploadLink | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [now, setNow] = useState(() => Date.now());
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    settingsService
      .openUploadLink()
      .then((opened) => {
        if (!cancelled) setLink(opened);
      })
      .catch((e: unknown) => {
        if (!cancelled) setError(e instanceof Error ? e.message : "Couldn't make a code.");
      });
    return () => {
      cancelled = true;
    };
  }, [attempt]);

  // Close the link when the sheet goes.
  useEffect(() => () => void settingsService.closeUploadLink().catch(() => {}), []);

  useEffect(() => {
    const timer = setInterval(() => {
      setNow(Date.now());
      onChanged();
    }, REFRESH_MS);
    return () => clearInterval(timer);
  }, [onChanged]);

  const secondsLeft = link ? Math.max(0, Math.round((Date.parse(link.expiresAt) - now) / 1000)) : 0;
  const expired = link !== null && secondsLeft === 0;

  const renew = () => {
    setLink(null);
    setError(null);
    setAttempt((n) => n + 1);
  };

  return (
    <div
      className="fixed inset-0 z-40 flex items-center justify-center bg-black/75 p-6"
      onClick={onClose}
      role="dialog"
      aria-modal="true"
      aria-label="Add photos from your phone"
    >
      <div
        className="flex w-full max-w-2xl items-center gap-6 rounded-2xl bg-gray-900 p-5 ring-1 ring-white/10"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="flex h-56 w-56 shrink-0 items-center justify-center overflow-hidden rounded-xl bg-white">
          {link && !expired && (
            <img
              src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(link.qrSvg)}`}
              alt="QR code for the photo page"
              className="h-full w-full"
            />
          )}
          {expired && (
            <button onClick={renew} className="px-4 text-center font-semibold text-black">
              Code expired. Tap for a new one
            </button>
          )}
          {!link && !error && <span className="text-sm text-gray-500">Making a code…</span>}
        </div>

        <div className="flex min-w-0 flex-1 flex-col gap-3 self-stretch">
          <div className="flex items-start justify-between">
            <h2 className="text-lg font-semibold text-white">Add photos from your phone</h2>
            <button
              onClick={onClose}
              className="-mr-2 -mt-2 rounded-full p-3 text-gray-400 hover:text-white focus:outline-none focus:ring-2 focus:ring-accent"
              aria-label="Close"
            >
              <X className="h-6 w-6" />
            </button>
          </div>
          <ol className="list-decimal space-y-1 pl-5 text-sm text-gray-300">
            <li>Scan the code with your phone's camera (same Wi-Fi).</li>
            <li>Type the name exactly as the phone shows it, pick a photo, and fit it in the circle.</li>
            <li>Tap Save. It shows up here right away.</li>
          </ol>
          {error && <p className="text-sm text-red-400">{error}</p>}
          {link && !expired && (
            <p className="mt-auto break-all text-xs text-gray-500">
              {link.url.replace(/\/add-photo\/.*/, "/add-photo/…")} · works for {Math.floor(secondsLeft / 60)}:
              {String(secondsLeft % 60).padStart(2, "0")}
            </p>
          )}
        </div>
      </div>
    </div>
  );
}
