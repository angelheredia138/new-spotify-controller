# PC Hub — Phone Popups: Missed-Texts Badge and Cleanup

Read `prompts/13-pc-hub-roadmap.md` first, especially §5 (Bluetooth). Phone popups shipped in `61b3b4b`.

## How it works today

iPhone → (BLE, ANCS) → `ancs4linux-observer` → D-Bus `ShowNotification(json)` / `DismissNotification(id)` → `deploy/phone-bridge.py` → `POST /api/phone/notifications[/{id}/dismiss]` (loopback only) → `PhoneNotificationHub` (filters to Messages, attaches the contact photo URL) → WebSocket `GET /api/phone/events` (session-gated) → `PhoneToasts`/`PhoneToast` at the top centre of every screen.

- **`DismissNotification` arrives when the text is read or cleared on the phone.** That's what makes a "missed" count possible.
- The hub **doesn't replay** anything; a screen only sees what arrives after it connects.
- ancs4linux **ignores notifications already on the phone when it connects** (pre-existing). Texts that arrived while the Pi was off are unknown to it.
- **Never log message text** (the bridge and hub log ids and app ids only). The repo is public; test fixtures use made-up names.

## 1. Drop the "Messages" label

The popup header shows the app name ("Messages") at the right of the sender. The developer: not needed. The popup's **countdown bar colour already says where it came from** (Messages green `#34c759`; Discord toasts use blurple `#5865f2`). Remove the label in `PhoneToast.tsx`. Keep the small green Messages badge on the avatar unless the developer says otherwise.

## 2. Missed-texts badge

The developer: "for imessage can we have a badge of what notifications i missed?" (earlier, for Discord, they described a little red badge with a number, top right, like Discord on the PC).

**Proposal to confirm:**
- **"Missed" = texts the Pi showed that are still unread on the phone**, i.e. no `DismissNotification` yet for that id. Reading a text on the phone removes it from the count, which keeps the badge honest.
- The **hub keeps a small in-memory list** of recent texts (cap ~50, drop after ~24 h), with `DismissNotification` marking them read. Add `GET /api/phone/missed` (session-gated) so a screen that loads later, or reloads, can show the badge. Push count changes over the existing stream (e.g. a `missed` event, or let the client fold show/dismiss).
- **Badge:** red pill with the count. Where? The top-right status row, left of the weather, is the obvious spot. Ask; a future Messages tile is the alternative.
- **Tap the badge** to open a simple list: avatar (photo or initials, reusing `SenderAvatar`), sender, time ("2m ago"), text. "Clear" clears the Pi's list only (there's no way to mark it read on the phone).
- **Limits to state plainly:** memory-only (lost on Pi/backend restart); texts that arrived while the Pi was off or disconnected never appear.

## Process

1. **Confirm the proposal** (meaning of missed, badge placement, clear behaviour). Stop for approval.
2. Backend: hub list and tests (`PhoneNotificationHubTests`); endpoint. Frontend: pure fold logic with tests (like `utils/phoneToasts.ts`); badge and list UI.
3. Deploy. Verify with real texts: receive two, read one on the phone, see the count go 2 → 1. Screenshots.
