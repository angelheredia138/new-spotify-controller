# Discord Voice Call Control — Frontend (Pi Kiosk UI)

You are an intelligent iterative co-developer working on the **Spotify Playback Controller**: a React (TypeScript) frontend and a C# .NET 8 Web API backend, running on a Raspberry Pi touchscreen to control the main Windows PC.

This prompt adds the **UI for Discord voice call control**. The backend is **done and verified live**. Real DM calls were detected, answered, controlled and hung up through the API. **Don't change the backend or the agent unless a real gap blocks the UI. If one does, stop and ask.**

**Work conservatively:** follow the patterns already in this repo, and never invent a new pattern where one exists.

---

## 0. Read first

- `docs/DISCORD_FEASIBILITY.md`: **§12** (the approved UI proposal) and **§14** (what was measured when the backend was built, including the Do Not Disturb finding).
- `agent/README.md`: requirements and known limits.
- `docs/AUDIT.md`, in particular:
  - **P0-1, P0-2**: a transient failure must never wedge the UI.
  - **P1-8**: out-of-order async writes.
  - **P1-9**: drag state versus server state on volume controls.
- `prompts/COPILOT_TEMPLATE.md`: the non-negotiable conventions.
- `frontend/src/context/PlaybackContext.tsx` + `playbackReducer.ts` + `playbackReducer.test.ts`: the Context + `useReducer` pattern to mirror, including how the reducer is unit-tested.
- `frontend/src/services/spotifyService.ts` + `apiError.ts`: the service and error pattern to mirror.
- `frontend/src/components/playback/*`: the visual language — `AnimatedBackground`, `PlaylistSelector` (sheet), `VolumeControl`.

---

## 1. The backend contract (verified; trust it)

All of these routes need the session cookie, the same as Spotify: `credentials: "include"`.

| Method | Route | Notes |
| --- | --- | --- |
| `GET` | `/api/discord/state` | `DiscordStateResponse` (below) |
| `WS` | `/api/discord/events` | Pushes `{"type":"state","state":DiscordStateResponse}` **on connect and on every change**. This is the primary data source |
| `POST` | `/api/discord/answer` | Body `{ channelId }`. 204 |
| `POST` | `/api/discord/leave` | 204 |
| `POST` | `/api/discord/incoming/dismiss` | Body `{ channelId }` or `{}`. 204. "Decline": clears the ring **on the Pi only**; Discord has no decline |
| `PUT` | `/api/discord/self/mute?value=` | 204 |
| `PUT` | `/api/discord/self/deafen?value=` | 204 |
| `PUT` | `/api/discord/participants/{userId}/volume?value=` | 0–200, clamped server-side. 204 |
| `PUT` | `/api/discord/participants/{userId}/mute?value=` | **Local** mute. 204 |

Commands return **204 with no body**. The resulting state change always arrives over the WebSocket, usually within about 30 ms, and for settings changes before the 204. **Never write state from a command's response.** The WebSocket is the single source of truth. That closes off P1-8 by design.

```ts
interface DiscordStateResponse {
  agent: {
    link: "disabled" | "offline" | "lost" | "connected";
    discord: "unknown" | "notRunning" | "connecting" | "needsAuthorization" | "scopeRevoked" | "ready";
    lastSeenAt: string | null;
    user: DiscordUser | null;
  };
  isStale: boolean;          // true ⇒ everything below is last-known: render greyed, never as live
  selfMute: boolean | null;  // null = unknown
  selfDeaf: boolean | null;  // deafened implies muted in Discord; treat selfDeaf as muted for display
  connectionState: "unknown" | "disconnected" | "awaitingEndpoint" | "authenticating" | "connecting"
    | "connected" | "voiceDisconnected" | "voiceConnecting" | "voiceConnected" | "noRoute" | "iceChecking";
  call: { channelId: string; channelType: number; name: string | null; participants: DiscordParticipant[] } | null;
  incomingCall: { channelId: string; caller: DiscordUser; receivedAt: string } | null;
}
interface DiscordUser { id: string; username: string; displayName: string; avatarUrl: string | null }
interface DiscordParticipant {
  user: DiscordUser; isSelf: boolean;
  volume: number;            // 0–200, may be fractional (e.g. 199.52)
  isMuted: boolean;          // local mute
  isSelfMuted: boolean; isSelfDeafened: boolean; isSpeaking: boolean;
}
```

Error bodies are `{ error, code }`. Branch on `code`, never on the HTTP status alone:

| Code | Status | UI meaning |
| --- | --- | --- |
| `DISCORD_DISABLED` | 503 | Hide Discord UI entirely |
| `DISCORD_AGENT_OFFLINE` | 503 | "Discord agent not running on the PC" |
| `DISCORD_AGENT_UNREACHABLE` | 503 | "PC unreachable — asleep or off" |
| `DISCORD_NOT_RUNNING` | 503 | "Discord isn't open on the PC" |
| `DISCORD_CONNECTING` | 503 | Transient; spinner |
| `DISCORD_REAUTH_REQUIRED` | 503 | "Re-authorize on the PC" (the one state needing a person at the PC) |
| `DISCORD_SCOPE_REVOKED` | 503 | "Discord withdrew permission" (see research risk 1) |
| `DISCORD_USER_NOT_IN_CALL` | 409 | They left; the next state push removes them. Not an error toast |
| `DISCORD_VOICE_SETTINGS_LOCKED` | 409 | "Another app controls Discord audio" |
| `DISCORD_TIMEOUT` / `DISCORD_RPC_ERROR` | 504 / 502 | Transient error toast |

Most of these states are also readable straight from `state.agent`, so the UI should render the status from state rather than waiting for a command to fail.

---

## 2. Scope

**In scope:** `frontend/` only.

- `models/discord.ts`: types mirroring §1 exactly.
- `services/discordService.ts`: the REST commands, mirroring `spotifyService.ts` and `apiError.ts`.
- `context/discordReducer.ts` + `DiscordContext.tsx` + `hooks/useDiscord.ts`:
  - The reducer takes pushed state.
  - The WebSocket client lives in the provider. It reconnects with backoff, **unconditionally**, and is never gated on believed state (P0-2).
  - While the socket is down, keep the last state but force `isStale`.
- Components, per research §12:
  1. **Incoming-call overlay.** Full screen, above `PlaybackPage`, using the `AnimatedBackground` blur with the caller's avatar.
     - Two large touch targets: **Answer** (`--color-spotify-green`) and **Decline**, which calls `dismiss`.
     - It disappears when `incomingCall` becomes null; the backend clears it on answer, caller hang-up, dismiss, or a 60 s timeout.
  2. **In-call bottom sheet.** Dismissible, in the `PlaylistSelector` visual family.
     - Holds self mute, self deafen, leave, and the participant list.
     - When dismissed, a **slim persistent call bar** stays, so a call is never invisible.
  3. **Participant row.**
     - Avatar with a **speaking ring** driven by `isSpeaking`, display name, and a local-mute toggle.
     - Volume as a **large −/+ stepper with a filled bar** (steps of 10, 0–200). Steppers, not sliders (P1-9).
     - About 150 ms debounce, with an optimistic display value that yields to the next pushed state.
     - No volume or mute controls on the `isSelf` row.
  4. **Connection-state indicator.** Show the `connectionState` transitions (`awaitingEndpoint` … `voiceConnected`), not a bare spinner.
  5. **Agent/Discord status.** Use the existing `ErrorMessage` / `LoadingSpinner` for every state in the §1 table.
     - Controls are **disabled, not hidden**, when not live.
     - Stale state is greyed.
- Reducer tests in the existing Vitest suite, mirroring `playbackReducer.test.ts`.

**Out of scope:** backend or agent changes; Spotify ducking on answer (deferred — opt-in, default off, research §12.5); guild channels.

---

## 3. Conventions (from `COPILOT_TEMPLATE.md` and the existing code)

- Functional components and hooks only; props interfaces exported; named exports.
- Tailwind with the existing tokens; `lucide-react` icons (`Phone`, `PhoneOff`, `Mic`, `MicOff`, `Headphones`, `HeadphoneOff`, `Volume2`).
- **Touch first.** Targets are at least 48 px; it's a small fullscreen kiosk.
- Accessible markup: buttons with labels, `aria-pressed` on toggles, a `role="dialog"` overlay with focus management.
- Use `VITE_API_BASE_URL` like the other services. Derive the WebSocket URL from it (or from `window.location` when it's empty) by swapping `http` → `ws`.

---

## 4. Phases

Report after each step in the template format (`✅ [step] complete / Modified: … / Build: pass|fail`). **Halt on any build or test failure.**

1. **Architecture proposal.** Component tree, where the overlay mounts relative to `PlaybackPage`, and the reducer's actions. **⛔ Stop for approval.**
2. Models and service.
3. Reducer, its tests, then the context and the WebSocket client.
4. Incoming-call overlay.
5. In-call sheet and the persistent call bar.
6. Participant rows and the volume stepper.
7. Status, stale and error states.
8. Manual check against the live backend. The developer has a second Discord account to place real calls.

### Acceptance criteria

- [ ] A real incoming DM call shows the overlay within about 1 s; Answer joins; Decline dismisses.
- [ ] The overlay disappears by itself when the caller hangs up.
- [ ] Mute, deafen, leave, per-person volume and per-person local mute all work from the touchscreen.
- [ ] Speaking rings animate for every participant.
- [ ] Killing the agent shows "agent offline" with greyed, disabled controls, and recovers by itself when the agent returns.
- [ ] Quitting Discord on the PC shows "Discord isn't open"; it recovers on reopen.
- [ ] `DISCORD_DISABLED` hides all Discord UI. Spotify playback is unchanged when Discord is off.
- [ ] `npm run build`, `npm run lint` and `npm test` all pass with zero warnings.
- [ ] No changes outside `frontend/`.

**If uncertain about any decision: ask, don't assume.**
