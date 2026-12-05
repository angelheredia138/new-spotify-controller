import { useCallback, useEffect, useState } from "react";
import { QrCode, Trash2 } from "lucide-react";
import * as settingsService from "../../services/settingsService";
import type { ContactPhoto } from "../../models/settings";
import { ContactAvatar } from "./ContactAvatar";
import { PhoneLinkSheet } from "./PhoneLinkSheet";

/**
 * The contact photos shown on text popups. Adding and renaming happen on the phone (the
 * hub has no keyboard): a QR code opens a page there. Removing happens here.
 */
export function ContactsSection() {
  const [contacts, setContacts] = useState<ContactPhoto[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [confirming, setConfirming] = useState<string | null>(null);
  const [linkOpen, setLinkOpen] = useState(false);

  const load = useCallback(async () => {
    try {
      setContacts(await settingsService.getContacts());
      setError(null);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Couldn't load the contacts.");
    }
  }, []);

  useEffect(() => {
    let cancelled = false;
    settingsService
      .getContacts()
      .then((loaded) => {
        if (!cancelled) setContacts(loaded);
      })
      .catch((e: unknown) => {
        if (!cancelled) setError(e instanceof Error ? e.message : "Couldn't load the contacts.");
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const remove = async (name: string) => {
    setConfirming(null);
    try {
      await settingsService.removeContact(name);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Couldn't remove the contact.");
    }
    await load();
  };

  return (
    <div className="flex min-h-0 flex-col gap-3">
      <button
        onClick={() => setLinkOpen(true)}
        className="flex h-14 shrink-0 items-center gap-3 rounded-xl bg-accent/15 px-4 text-left ring-1 ring-accent/40 active:scale-[0.98] focus:outline-none focus:ring-2 focus:ring-accent"
      >
        <QrCode className="h-6 w-6 shrink-0 text-accent-light" aria-hidden />
        <div className="min-w-0">
          <p className="font-semibold text-white">Add or rename from your phone</p>
          <p className="truncate text-xs text-gray-400">Scan a code, pick a photo, crop it to a circle</p>
        </div>
      </button>

      {error && <p className="text-sm text-red-400">{error}</p>}

      {contacts?.length === 0 && (
        <p className="text-sm text-gray-400">No contact photos yet. Texts from people without one show their initials.</p>
      )}

      <ul className="grid grid-cols-2 gap-2">
        {contacts?.map((contact) => (
          <li
            key={contact.name}
            className="flex h-16 items-center gap-3 rounded-xl bg-white/[0.07] pl-3 pr-1 ring-1 ring-white/10"
          >
            <ContactAvatar name={contact.name} src={settingsService.contactPhotoSrc(contact.fileName)} />
            {confirming === contact.name ? (
              <>
                <span className="min-w-0 flex-1 truncate text-sm text-white">Remove?</span>
                <button
                  onClick={() => setConfirming(null)}
                  className="h-11 rounded-full px-3 text-sm text-gray-300 focus:outline-none focus:ring-2 focus:ring-accent"
                >
                  Keep
                </button>
                <button
                  onClick={() => void remove(contact.name)}
                  className="h-11 rounded-full bg-red-600 px-3 text-sm font-semibold text-white focus:outline-none focus:ring-2 focus:ring-red-400"
                >
                  Remove
                </button>
              </>
            ) : (
              <>
                <span className="min-w-0 flex-1 truncate font-semibold text-white">{contact.name}</span>
                <button
                  onClick={() => setConfirming(contact.name)}
                  className="flex h-12 w-12 items-center justify-center rounded-full text-gray-400 hover:text-white focus:outline-none focus:ring-2 focus:ring-accent"
                  aria-label={`Remove ${contact.name}`}
                >
                  <Trash2 className="h-5 w-5" aria-hidden />
                </button>
              </>
            )}
          </li>
        ))}
      </ul>

      {linkOpen && <PhoneLinkSheet onChanged={load} onClose={() => setLinkOpen(false)} />}
    </div>
  );
}
