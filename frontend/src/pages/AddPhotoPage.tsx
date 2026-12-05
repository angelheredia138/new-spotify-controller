import { useCallback, useEffect, useRef, useState } from "react";
import { useParams } from "react-router-dom";
import { Check, ImagePlus, Pencil } from "lucide-react";
import * as settingsService from "../services/settingsService";
import type { ContactPhoto } from "../models/settings";
import { CircleCropper, type CircleCropperHandle } from "../components/settings/CircleCropper";
import { ContactAvatar } from "../components/settings/ContactAvatar";

type LinkState = "checking" | "open" | "closed";

const inputClass =
  "h-12 w-full rounded-xl bg-white/10 px-4 text-base text-white placeholder:text-gray-500 focus:outline-none focus:ring-2 focus:ring-accent";
const buttonClass =
  "flex h-12 items-center justify-center gap-2 rounded-full px-5 font-semibold transition-transform active:scale-[0.97] disabled:opacity-40 focus:outline-none focus:ring-2 focus:ring-accent";

/** Loads a picked file as an image element. */
function loadImage(file: File): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const image = new Image();
    image.onload = () => resolve(image);
    image.onerror = () => reject(new Error("That file isn't a picture this phone can open."));
    image.src = URL.createObjectURL(file);
  });
}

/**
 * The phone's page, opened from the QR code on the hub's settings screen: add a contact
 * photo (name, picture, fit it in the circle), or rename a contact or give them a new
 * photo. No login; the link in the address is the key, and it works while the hub
 * shows the code.
 */
export function AddPhotoPage() {
  const { token = "" } = useParams();
  const [linkState, setLinkState] = useState<LinkState>("checking");
  const [contacts, setContacts] = useState<ContactPhoto[]>([]);
  const [name, setName] = useState("");
  const [image, setImage] = useState<HTMLImageElement | null>(null);
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ text: string; isError: boolean } | null>(null);
  const [renaming, setRenaming] = useState<{ from: string; to: string } | null>(null);
  const cropper = useRef<CircleCropperHandle>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const formTop = useRef<HTMLDivElement>(null);

  const loadContacts = useCallback(async () => {
    try {
      setContacts(await settingsService.getLinkContacts(token));
    } catch {
      // The status check reports a closed link.
    }
  }, [token]);

  useEffect(() => {
    let cancelled = false;
    settingsService
      .checkUploadLink(token)
      .then(() => {
        if (cancelled) return;
        setLinkState("open");
        void loadContacts();
      })
      .catch(() => {
        if (!cancelled) setLinkState("closed");
      });
    return () => {
      cancelled = true;
    };
  }, [token, loadContacts]);

  const fail = (e: unknown, fallback: string) => {
    const text = e instanceof Error ? e.message : fallback;
    setMessage({ text, isError: true });
    if (text.includes("expired")) setLinkState("closed");
  };

  const pick = async (file: File | undefined) => {
    if (!file) return;
    try {
      setImage(await loadImage(file));
      setMessage(null);
    } catch (e) {
      fail(e, "Couldn't open that picture.");
    }
  };

  const save = async () => {
    if (!cropper.current || !name.trim()) return;
    setSaving(true);
    try {
      const saved = await settingsService.uploadContactPhoto(token, name, await cropper.current.toBlob());
      setMessage({ text: `Saved for ${saved.name}. It's on the hub now.`, isError: false });
      setName("");
      setImage(null);
      await loadContacts();
    } catch (e) {
      fail(e, "Couldn't send the photo.");
    } finally {
      setSaving(false);
    }
  };

  const rename = async () => {
    if (!renaming || !renaming.to.trim()) return;
    try {
      await settingsService.renameContact(token, renaming.from, renaming.to);
      setRenaming(null);
      setMessage({ text: `Renamed to ${renaming.to.trim()}.`, isError: false });
      await loadContacts();
    } catch (e) {
      fail(e, "Couldn't rename the contact.");
    }
  };

  const newPhotoFor = (contactName: string) => {
    setName(contactName);
    setImage(null);
    formTop.current?.scrollIntoView({ behavior: "smooth" });
    fileInput.current?.click();
  };

  if (linkState !== "open") {
    return (
      <div className="flex min-h-screen items-center justify-center bg-black p-6 text-center hub-bg">
        <p className="text-lg text-gray-300">
          {linkState === "checking"
            ? "Checking the link…"
            : "This link has expired. Open Settings › Contacts on the hub and scan the new code."}
        </p>
      </div>
    );
  }

  return (
    <div className="min-h-screen hub-bg px-4 pb-10 pt-6 text-white">
      <div className="mx-auto flex max-w-md flex-col gap-6">
        <div ref={formTop}>
          <h1 className="text-2xl font-semibold">Add a contact photo</h1>
          <p className="mt-1 text-sm text-gray-400">
            Shown on the hub when this person texts you. Type their name exactly as your phone shows it.
          </p>
        </div>

        <div className="flex flex-col gap-4">
          <input
            className={inputClass}
            placeholder="Name, e.g. kit ♡"
            value={name}
            onChange={(e) => setName(e.target.value)}
            maxLength={64}
            autoComplete="off"
          />

          <input
            ref={fileInput}
            type="file"
            accept="image/*"
            className="hidden"
            onChange={(e) => {
              void pick(e.target.files?.[0]);
              e.target.value = "";
            }}
          />

          {image ? (
            <CircleCropper key={image.src} ref={cropper} image={image} />
          ) : (
            <button
              onClick={() => fileInput.current?.click()}
              className="flex h-40 flex-col items-center justify-center gap-2 rounded-2xl border-2 border-dashed border-white/20 text-gray-300 active:bg-white/5"
            >
              <ImagePlus className="h-8 w-8" aria-hidden />
              Choose a photo
            </button>
          )}

          <div className="flex gap-3">
            {image && (
              <button onClick={() => fileInput.current?.click()} className={`${buttonClass} bg-white/10 text-white`}>
                Another photo
              </button>
            )}
            <button
              onClick={() => void save()}
              disabled={!image || !name.trim() || saving}
              className={`${buttonClass} flex-1 bg-accent text-black`}
            >
              <Check className="h-5 w-5" aria-hidden />
              {saving ? "Saving…" : "Save"}
            </button>
          </div>

          {message && (
            <p className={`text-sm ${message.isError ? "text-red-400" : "text-accent-light"}`}>{message.text}</p>
          )}
        </div>

        {contacts.length > 0 && (
          <div className="flex flex-col gap-2">
            <h2 className="text-xs font-semibold uppercase tracking-wider text-gray-400">On the hub</h2>
            {contacts.map((contact) => (
              <div key={contact.name} className="flex items-center gap-3 rounded-xl bg-white/[0.07] p-3 ring-1 ring-white/10">
                <ContactAvatar name={contact.name} src={settingsService.linkPhotoSrc(token, contact.fileName)} />
                {renaming?.from === contact.name ? (
                  <>
                    <input
                      className={`${inputClass} h-10 min-w-0 flex-1`}
                      value={renaming.to}
                      onChange={(e) => setRenaming({ from: contact.name, to: e.target.value })}
                      onKeyDown={(e) => e.key === "Enter" && void rename()}
                      maxLength={64}
                      autoFocus
                    />
                    <button onClick={() => void rename()} className={`${buttonClass} h-10 bg-accent px-4 text-black`}>
                      OK
                    </button>
                  </>
                ) : (
                  <>
                    <span className="min-w-0 flex-1 truncate font-semibold">{contact.name}</span>
                    <button
                      onClick={() => setRenaming({ from: contact.name, to: contact.name })}
                      className="flex h-10 w-10 items-center justify-center rounded-full text-gray-300 active:bg-white/10"
                      aria-label={`Rename ${contact.name}`}
                    >
                      <Pencil className="h-4 w-4" aria-hidden />
                    </button>
                    <button
                      onClick={() => newPhotoFor(contact.name)}
                      className="flex h-10 w-10 items-center justify-center rounded-full text-gray-300 active:bg-white/10"
                      aria-label={`New photo for ${contact.name}`}
                    >
                      <ImagePlus className="h-4 w-4" aria-hidden />
                    </button>
                  </>
                )}
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
