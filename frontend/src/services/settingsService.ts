import type { ContactPhoto, HubSettings, PhoneLinkStatus, UploadLink } from "../models/settings";
import { toApiError } from "./apiError";

const API_BASE = import.meta.env.VITE_API_BASE_URL ?? "";

async function request<T>(path: string, method: string, failure: string, body?: unknown): Promise<T> {
  const response = await fetch(`${API_BASE}${path}`, {
    method,
    credentials: "include",
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  if (!response.ok) {
    throw await toApiError(response, failure);
  }

  return (response.status === 204 ? undefined : await response.json()) as T;
}

/** The hub's theme and tiles. Open to anyone (nothing private). */
export function getSettings(): Promise<HubSettings> {
  return request("/api/settings", "GET", "Couldn't load the settings.");
}

/** Saves the theme and tiles; returns them as the Pi saved them. */
export function saveSettings(settings: HubSettings): Promise<HubSettings> {
  return request("/api/settings", "PUT", "Couldn't save the settings.", settings);
}

/** Every contact photo on the Pi. */
export function getContacts(): Promise<ContactPhoto[]> {
  return request("/api/settings/contacts", "GET", "Couldn't load the contacts.");
}

export function removeContact(name: string): Promise<void> {
  return request("/api/settings/contacts/remove", "POST", "Couldn't remove the contact.", { name });
}

/** Opens a link (and QR code) for a phone to add photos. */
export function openUploadLink(): Promise<UploadLink> {
  return request("/api/settings/contacts/upload-link", "POST", "Couldn't make a link for your phone.");
}

export function closeUploadLink(): Promise<void> {
  return request("/api/settings/contacts/upload-link", "DELETE", "Couldn't close the link.");
}

export function getPhoneStatus(): Promise<PhoneLinkStatus> {
  return request("/api/settings/phone", "GET", "Couldn't check the phone.");
}

export function startPairing(): Promise<PhoneLinkStatus> {
  return request("/api/settings/phone/pair", "POST", "Couldn't start pairing.");
}

export function stopPairing(): Promise<PhoneLinkStatus> {
  return request("/api/settings/phone/pair/stop", "POST", "Couldn't stop pairing.");
}

/** The contact photo's URL. */
export function contactPhotoSrc(fileName: string): string {
  return `${API_BASE}/api/phone/contacts/${encodeURIComponent(fileName)}`;
}

// ── The phone's page (no login; the link's token is the key) ──

/** When the upload link stops working; throws when it already has. */
export async function checkUploadLink(token: string): Promise<string> {
  const status = await request<{ expiresAt: string }>(
    `/api/photo-upload/${encodeURIComponent(token)}`,
    "GET",
    "This link doesn't work any more.",
  );
  return status.expiresAt;
}

/** The contacts on the hub, as the phone's page lists them. */
export function getLinkContacts(token: string): Promise<ContactPhoto[]> {
  return request(`/api/photo-upload/${encodeURIComponent(token)}/contacts`, "GET", "Couldn't load the contacts.");
}

/** A contact's photo, through the upload link. */
export function linkPhotoSrc(token: string, fileName: string): string {
  return `${API_BASE}/api/photo-upload/${encodeURIComponent(token)}/photos/${encodeURIComponent(fileName)}`;
}

/** Renames a contact from the phone. */
export function renameContact(token: string, name: string, newName: string): Promise<void> {
  return request(`/api/photo-upload/${encodeURIComponent(token)}/rename`, "POST", "Couldn't rename the contact.", {
    name,
    newName,
  });
}

/** Sends a cropped photo for a contact. */
export async function uploadContactPhoto(token: string, name: string, photo: Blob): Promise<ContactPhoto> {
  const form = new FormData();
  form.append("name", name);
  form.append("photo", photo, "photo.png");

  const response = await fetch(`${API_BASE}/api/photo-upload/${encodeURIComponent(token)}`, {
    method: "POST",
    body: form,
  });

  if (!response.ok) {
    throw await toApiError(response, "Couldn't send the photo.");
  }

  return (await response.json()) as ContactPhoto;
}
