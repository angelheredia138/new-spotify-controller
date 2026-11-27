# Discord Voice Call Control — Backend Implementation (Pi + Windows Agent)

You are an intelligent iterative co-developer working on the **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend running on a Raspberry Pi to remotely control a main Windows PC.

This prompt adds **Discord voice call control**. Feasibility is already proven — see `docs/DISCORD_FEASIBILITY.md`. Every capability below was demonstrated live against a real Discord client and a real DM call. **Do not re-research the Discord API; §3 is the verified reference.**

**Work conservatively:** follow the patterns already in this repo. Never invent a new pattern where one exists.

---

## 0. Read first

- `docs/DISCORD_FEASIBILITY.md` — the research this builds on. §4 (what works), §5 (measured constraints), §8 (architecture)
- `docs/AUDIT.md` — especially **P0-1, P0-2** (never let a transient failure wedge the UI), **P1-5** (polling cost), **P1-8** (out-of-order async), **P1-20** (don't treat every error as auth failure)
- `prompts/COPILOT_TEMPLATE.md` — the non-negotiable conventions
- `backend/src/SpotifyController.Api/Controllers/SpotifyControllerBase.cs` — the `ExecuteAsync` validate → execute → map-failure shape to mirror
- `backend/src/SpotifyController.Infrastructure/DependencyInjection.cs` — where services register
- `backend/src/SpotifyController.Core/Exceptions/` — the typed-exception pattern

---

## 1. Topology — read this twice, it drives everything

Discord's RPC surface is **loopback-only**. This was measured, not assumed: port 6463 binds to `127.0.0.1`, and connecting to the PC's own LAN IP returns `ECONNREFUSED`. **The Pi cannot talk to Discord. Ever.**

```text
Raspberry Pi                                  Windows PC
┌────────────────────────┐                    ┌──────────────────────────┐
│ Chromium kiosk (React) │                    │  Discord desktop client  │
│          ↕  REST + WS  │                    │          ↕ named pipe    │
│ SpotifyController.Api  │ ←─── LAN WS ─────→ │  DiscordAgent (.NET 8)   │
└────────────────────────┘   bearer token     └──────────────────────────┘
```

Two processes on two machines:

| | Runs on | Job |
| --- | --- | --- |
| **`DiscordAgent`** | Windows PC | The **only** thing that touches Discord. Owns the named pipe, the OAuth token, and event subscriptions. Translates RPC ⇄ a small JSON protocol |
| **`SpotifyController.Api`** | Pi | Never touches Discord. Speaks to the agent, exposes REST + WebSocket to the kiosk browser exactly as it already does for Spotify |

---

## 2. Scope

**In scope — backend only, both sides:**

- Part A: the `DiscordAgent` Windows worker
- Part B: `IDiscordService` + implementation + controller + browser WebSocket relay on the Pi
- The wire contract between them
- Configuration, DI, logging, failure-state mapping, unit tests

**Explicitly out of scope — do not build:**

- **Any frontend work.** No React components, no context, no hooks, no services in `frontend/`. A later prompt covers the UI (see `docs/DISCORD_FEASIBILITY.md` §12 for the intended design)
- Spotify ducking/pausing on call answer — deferred, and it is opt-in when it lands
- Guild voice channel support — DMs and group DMs cover every requirement
- Anything involving self-bots or user tokens (ToS violation — see §7.4 of the research)

---

## 3. Verified Discord RPC reference

**All of this is measured, not documentation. Trust it over anything you find online — several official docs pages are provably wrong.**

### 3.1 Transport

- Named pipe: `\\?\pipe\discord-ipc-{0..9}` — probe 0 upward until one connects. Use `NamedPipeClientStream`.
- **Do not use the WebSocket transport** (ports 6463–6472). It is deprecated in Discord's own docs.
- Framing: `[4-byte LE opcode][4-byte LE length][UTF-8 JSON body]`
- Opcodes: `0=HANDSHAKE, 1=FRAME, 2=CLOSE, 3=PING, 4=PONG`. Reply to `PING` with `PONG` echoing the payload.
- Handshake body: `{"v":1,"client_id":"<id>"}` → replies with a `READY` dispatch.
- Bad client ID → `CLOSE` frame `{"code":4000,"message":"Invalid Client ID"}`.

### 3.2 Authorization (owner exception — works, but see risk)

1. `AUTHORIZE` → `{"cmd":"AUTHORIZE","args":{"client_id":"…","scopes":["rpc","rpc.voice.read","rpc.voice.write","rpc.notifications.read"]}}` → returns `{"code":"…"}`. **Shows a consent dialog the user must click.**
2. Exchange at `POST https://discord.com/api/v10/oauth2/token` (`grant_type=authorization_code`, `redirect_uri=http://127.0.0.1`) → `access_token`, `refresh_token`, `expires_in: 604800` (7 days).
3. `AUTHENTICATE` → `{"cmd":"AUTHENTICATE","args":{"access_token":"…"}}`.

No `rpc_token` is needed. Scope enforcement is real — unrequested scopes are refused with `4006`.

### 3.3 Commands used

| Command | Args | Notes |
| --- | --- | --- |
| `GET_VOICE_SETTINGS` | — | Returns `mute`, `deaf`, `input`, `output`, `mode` |
| `SET_VOICE_SETTINGS` | `{mute?}` / `{deaf?}` | Client-global. **Only pass fields you are changing** |
| `GET_SELECTED_VOICE_CHANNEL` | — | Channel + `voice_states[]`, or `null` when not in a call |
| `SELECT_VOICE_CHANNEL` | `{channel_id, force?, timeout?, navigate?}` | `channel_id: null` leaves. Works for DMs and group DMs |
| `SET_USER_VOICE_SETTINGS` | `{user_id, volume?, mute?, pan?}` | **Local** mute. Volume `0–200` |
| `SUBSCRIBE` / `UNSUBSCRIBE` | `evt` + args | Some events need `{channel_id}` |

### 3.4 Events

Passive (no args): `NOTIFICATION_CREATE`, `VOICE_CHANNEL_SELECT`, `VOICE_CONNECTION_STATUS`, `VOICE_SETTINGS_UPDATE`, `CURRENT_USER_UPDATE`.

Per-channel (require `{channel_id}`): `VOICE_STATE_CREATE` / `_UPDATE` / `_DELETE`, `SPEAKING_START`, `SPEAKING_STOP`.

**Incoming call detection** — `NOTIFICATION_CREATE` with `message.type === 3` (Discord's `CALL` type). Ordinary chat messages arrive on the same event with `type: 0`, so **filter on `message.type`, never on the `body` string**:

```json
{
  "channel_id": "669304081109745703",
  "message": { "type": 3, "author": { "id": "…", "username": "…" } },
  "icon_url": "https://cdn.discordapp.com/avatars/…",
  "title": "ooeygooeyeuey",
  "body": "ooeygooeyeuey started a call."
}
```

`channel_id` is what you pass straight to `SELECT_VOICE_CHANNEL` to answer. `author` + `icon_url` give the caller's name and avatar with no extra fetch.

**Answering** — issue `SELECT_VOICE_CHANNEL` with that `channel_id`. Measured at 40 ms; the caller appears in `voice_states` on join.

**Connection state machine** from `VOICE_CONNECTION_STATUS`:

```text
DISCONNECTED → AWAITING_ENDPOINT → CONNECTING → AUTHENTICATING
             → VOICE_CONNECTING → VOICE_CONNECTED
```

⚠️ It also repeats every ~5 s while connected, carrying a 20-entry ping array. **Forward only `state` transitions** (and optionally `average_ping`). Do not relay every occurrence — that is the P1-5 mistake in a new costume.

`guild_id: null` on `VOICE_CHANNEL_SELECT` distinguishes a DM/group-DM call from a guild channel. Channel `type: 1` = DM, `type: 3` = group DM.

### 3.5 Measured constraints — design around these

| Constraint | Detail |
| --- | --- |
| Volume range | Exactly `0–200`. `250` → `ERROR 4000: "volume" must be less than or equal to 200`. Clamp before sending |
| Per-user settings | **Only work for users currently in your call.** Otherwise `ERROR 4010: Invalid user id`. Build state from `voice_states`, never a stored roster |
| `SET_VOICE_SETTINGS` rate | **Not a problem.** 10 back-to-back calls: 21 ms total, avg 2 ms, zero errors. Debounce for tidiness, not survival |
| **Connection** rate limit | **2 per minute.** Reconnect with exponential backoff, floor ≥30 s. A naive retry loop locks itself out |
| Exclusive lock | Only one app may modify voice settings at a time. If another RPC tool (Stream Deck, Touch Portal) grabs it, our writes fail — surface this distinctly |
| Token lifetime | 7 days. Refresh before expiry; on refresh failure surface "re-authorize", do not crash-loop |

### 3.6 Error codes seen

`4000` invalid client ID / bad argument · `4006` not authenticated or invalid scope · `4010` invalid user id. Errors arrive as a normal frame with `"evt":"ERROR"` and `data: {code, message}` — **not** as a transport failure. Map them to typed exceptions.

---

## 4. Decision to confirm before you write code

**Which side listens?** The research (§8.3) assumed the agent listens and the Pi dials out. On reflection the inverse is probably better, and I want an explicit decision rather than a default:

| | Agent listens, Pi connects | **Agent connects out to the Pi** |
| --- | --- | --- |
| Listening port on the Windows PC | Yes — needs a firewall rule and triggers a Windows firewall prompt | **None.** Outbound only |
| Reconnect logic lives | Pi | Agent — which already owns Discord reconnect logic, so one backoff implementation covers both |
| PC sleep/wake | Pi retries blindly | Agent reconnects naturally on wake |
| Pi already has a public listener | — | Yes, Kestrel on `0.0.0.0:5000`. Reuses existing hosting |

**Recommendation: the agent dials out to the Pi.** It removes any inbound exposure from the more sensitive machine and puts all reconnection in one place. This supersedes §8.3 of the research document — if you adopt it, update that section so the two do not disagree.

**⛔ Propose your architecture and stop for approval before implementing** (per `COPILOT_TEMPLATE.md` Phase 1).

---

## 5. Part A — `DiscordAgent` (Windows PC)

New solution at `agent/`, **not** added to `SpotifyController.sln` — different OS, machine, and deploy lifecycle.

```text
agent/
  DiscordAgent.sln
  src/DiscordAgent/
    Rpc/          DiscordRpcClient, frame codec, command/event types
    Auth/         Authorization flow, token refresh, encrypted persistence
    Transport/    Link to the Pi (per the §4 decision)
    Models/       Shared contract DTOs
    Worker.cs, Program.cs, appsettings.json
```

### Requirements

1. **RPC client** — named pipe discovery `0..9`, frame codec, handshake, request/response correlation by `nonce`, event dispatch, `PING`/`PONG`.
2. **Authorization** — a `--authorize` CLI mode running the consent flow interactively on first setup. Normal startup loads the persisted token and refreshes when near expiry.
3. **Token persistence** — encrypted at rest, mirroring how the Pi stores `session.dat` (ASP.NET Core Data Protection). **Never log tokens or the client secret.**
4. **Subscriptions** — on connect: the passive events from §3.4. On joining a channel: the per-channel events for that `channel_id`, unsubscribed on leave.
5. **State model** — maintain current call state (channel id/type, participants with volume/mute/speaking, self mute/deafen, connection state) and push changes.
6. **Resilience** — reconnect to the pipe with exponential backoff (floor ≥30 s, §3.5). Survive Discord closing, restarting, and updating mid-session. **Never exit on a transient failure.**
7. **Security** — bearer token from config, constant-time comparison, never in source. See research §8.4.
8. **Lifecycle** — a Scheduled Task at logon, **running as the interactive user**. Ship an install script. **Do not build a Windows Service** — services run in session 0 as `LocalSystem`, and Discord's pipe is ACL'd to the interactive user; it will not work.

---

## 6. Part B — Pi backend

Follow Clean Architecture exactly as the Spotify code does.

### `SpotifyController.Core`

- `Interfaces/IDiscordService.cs` — `GetStateAsync`, `AnswerCallAsync`, `LeaveCallAsync`, `SetSelfMuteAsync`, `SetSelfDeafenAsync`, `SetUserVolumeAsync`, `SetUserMuteAsync`. All `async Task<T>` with `CancellationToken`.
- `Models/` — `DiscordStateResponse`, `DiscordParticipant`, `DiscordIncomingCall`, `DiscordConnectionState` (enum mirroring §3.4), `DiscordAgentStatus`.
- `Configuration/DiscordAgentOptions.cs` — endpoint, bearer token, timeouts. Registered with `.ValidateDataAnnotations().ValidateOnStart()` (fixes the P2-31 class of bug for this feature from the start).
- `Exceptions/DiscordAgentException.cs` — carries the RPC error code so `4010` is not mistaken for an auth failure (the P1-20 lesson).

### `SpotifyController.Infrastructure`

- `Services/DiscordAgentClient.cs` implementing `IDiscordService` — owns the agent link, correlates request/response by id, exposes an event stream, reconnects with backoff.
- Register in `DependencyInjection.cs` alongside the existing services.

### `SpotifyController.Api`

Thin `DiscordController`, mirroring `SpotifyControllerBase.ExecuteAsync`:

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/api/discord/state` | Current call state + agent status |
| `POST` | `/api/discord/answer` | Body `{ channelId }` |
| `POST` | `/api/discord/leave` | Hang up |
| `PUT` | `/api/discord/self/mute?value=` | Self mute |
| `PUT` | `/api/discord/self/deafen?value=` | Self deafen |
| `PUT` | `/api/discord/participants/{userId}/volume?value=` | 0–200, clamped |
| `PUT` | `/api/discord/participants/{userId}/mute?value=` | Local mute |
| `WS` | `/api/discord/events` | Browser event stream |

Map failures to honest status codes: agent unreachable → `503`; Discord not running → `503` with a distinct reason; `4010` → `409`; voice settings locked → `409`. Never a bare `500`.

### Failure states the API must express distinctly

Per research §8.5 and the P0-1/P0-2 lesson — a transient failure must never wedge or silently stale the UI:

`agent offline` · `Discord not running` · `PC unreachable` · `token expired, re-authorize on the PC` · `LAN drop / reconnecting` · `voice settings locked by another app`

---

## 7. Wire contract (Pi ⇄ agent)

JSON over WebSocket. Commands are correlated request/response; events are unsolicited.

**Pi → agent:**

```json
{ "id": "c1", "cmd": "answer",        "channelId": "669304081109745703" }
{ "id": "c2", "cmd": "leave" }
{ "id": "c3", "cmd": "setSelfMute",   "value": true }
{ "id": "c4", "cmd": "setSelfDeaf",   "value": false }
{ "id": "c5", "cmd": "setUserVolume", "userId": "668…", "volume": 150 }
{ "id": "c6", "cmd": "setUserMute",   "userId": "668…", "value": true }
{ "id": "c7", "cmd": "getState" }
```

**Agent → Pi, responses:**

```json
{ "id": "c1", "ok": true,  "data": { … } }
{ "id": "c5", "ok": false, "error": { "code": 4010, "message": "Invalid user id" } }
```

**Agent → Pi, events:**

```json
{ "type": "incomingCall",    "channelId": "…", "from": { "id": "…", "username": "…", "avatarUrl": "…" } }
{ "type": "connectionState", "state": "VOICE_CONNECTED" }
{ "type": "callState",       "channelId": "…", "channelType": 1, "participants": [ … ] }
{ "type": "speaking",        "userId": "…", "speaking": true }
{ "type": "voiceSettings",   "mute": false, "deaf": false }
{ "type": "agentStatus",     "discordConnected": true, "authorized": true }
```

Every async write into Pi-side state must be guarded by a monotonically increasing request id so a slow response cannot overwrite a fresher one (**P1-8**).

---

## 8. Non-negotiable rules

**C# / backend** (from `COPILOT_TEMPLATE.md`):

- Clean Architecture layering. Controllers are thin and delegate immediately.
- Services depend on interfaces only, injected via DI.
- `HttpClient` via `IHttpClientFactory` / typed clients — never `new HttpClient()`.
- Config via strongly-typed `IOptions<T>` — never raw `IConfiguration` lookups in services.
- **PascalCase everywhere, no underscore prefixes.**
- XML doc comments on all public members.
- `async/await` for all I/O. No `.Result`, no `.Wait()`.
- Return typed DTOs, not raw responses.
- `CancellationToken` on I/O methods.

**Feature-specific:**

- The agent is the only component that speaks RPC. The Pi backend must contain **zero** Discord protocol knowledge.
- Never log access tokens, refresh tokens, or the client secret.
- Filter `VOICE_CONNECTION_STATUS` to state transitions before it crosses the network.
- Clamp volume to 0–200 before sending.
- Treat RPC `ERROR` frames as typed failures, not transport errors.

---

## 9. Phases

Build in this order, reporting after each step in the `COPILOT_TEMPLATE.md` format (`✅ [step] complete / Modified: … / Build: pass|fail`). **Halt on any build error.**

1. **Architecture proposal** — including the §4 decision. **⛔ Stop for approval.**
2. Agent: RPC client + framing + handshake. Verify against the live client.
3. Agent: authorization, token persistence, refresh.
4. Agent: state model, subscriptions, event filtering.
5. Agent: link to the Pi + bearer auth + reconnection.
6. Agent: lifecycle install script.
7. Pi: Core interfaces, DTOs, options, exceptions.
8. Pi: `DiscordAgentClient` + DI registration.
9. Pi: controller + failure mapping.
10. Pi: browser WebSocket relay.
11. Tests.

### Acceptance criteria

- [ ] Agent connects to Discord, authorizes on first run, and survives a restart already authorized
- [ ] Agent reconnects cleanly after Discord is closed and reopened, respecting the ≥30 s backoff floor
- [ ] Incoming DM call raises an `incomingCall` event on the Pi within ~2 s
- [ ] `POST /api/discord/answer` joins the call; the caller appears in the participant list
- [ ] Leave, self mute, self deafen, per-user volume, and per-user local mute all work through the REST API
- [ ] Speaking events reach the browser WebSocket
- [ ] Every failure state in §6 is distinguishable through the API — no bare `500`s
- [ ] Killing the agent mid-session leaves the Pi reporting "agent offline" and recovering on its own when it returns
- [ ] Both solutions build with zero warnings
- [ ] **No changes under `frontend/`**
- [ ] No regressions in Spotify playback

### Tests (xUnit, mirroring `backend/tests/`)

- Frame codec round-trip, including split and coalesced reads
- `NOTIFICATION_CREATE` classification: `type: 3` is a call, `type: 0` is not
- Connection-state transition filtering (repeats suppressed, transitions kept)
- Volume clamping at both bounds
- Error-code mapping (`4010` → conflict, not auth failure)
- Reconnect backoff honours the floor
- Request-id guarding against out-of-order responses

---

## 10. Known risks to design against

From `docs/DISCORD_FEASIBILITY.md` §9:

1. **The owner scope exception is undocumented** and contradicts Discord's written policy. It works today. If it is ever withdrawn, `AUTHORIZE` fails with `invalid_scope` — the agent must report that as a clear, actionable state rather than a crash.
2. **`NOTIFICATION_CREATE` mirrors desktop notifications.** A muted DM or Do Not Disturb may suppress it and silently break call detection. **Test this early** — it is cheap and it is the one thing that could quietly kill requirement 1. If confirmed, document it as a setup requirement.
3. **Group DM rings were never captured** — only the 1:1 ring. The mechanism looks channel-type agnostic; verify.

**If uncertain about any decision: ask, don't assume.**
