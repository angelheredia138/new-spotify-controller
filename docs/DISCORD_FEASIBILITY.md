# Discord Voice Call Control from the Pi Appliance — Feasibility Research

**Date:** 2026-09-06 (research) · 2026-11-27 (backend implemented; see [§14](#14-implementation-findings-2026-11-27))
**Status:** Complete. All three Phase 0 questions answered empirically against a live Discord client and a real DM call. The backend half (`agent/` plus the Pi's `/api/discord/*`) is now built and verified live.
**Scope:** Decision document. The research itself wrote no application code; the implementation that followed is described in §14 and [`agent/README.md`](../agent/README.md).

---

## 1. Verdict

**This works. Every one of the six requirements was demonstrated live, including the one nobody had documented — answering a ringing DM call, which the prototype did automatically in 40 ms.** The single biggest risk is no longer technical but political: the app-owner exception that grants the restricted `rpc.voice.*` scopes is real and working, but it is *undocumented* — Discord's own docs say these scopes are "only available to approved partners," so the capability rests on behaviour Discord has never promised and could withdraw. The recommended path is a .NET 8 companion agent on the Windows PC, because the Pi provably cannot reach Discord at all.

Headline results, all measured on this machine against a real group DM and a real one-to-one DM call:

| Requirement | Result |
| --- | --- |
| 1. See an incoming call and answer it | **works** — detected via `NOTIFICATION_CREATE`, answered in **40 ms** |
| 2. Leave / hang up | **works** — 162 ms |
| 3. Mute / unmute own mic | **works** — 28 / 25 ms |
| 4. Deafen / undeafen | **works** — 54 / 47 ms |
| 5. Per-user volume | **works** — full 0–200 range, ~5 ms |
| 6. See who is in the call and who is speaking | **works** — full participant list + live speaking events |

---

## 0.1 What was tested, and how

Everything below marked **works** was executed against `Discord.exe` 1.0.9256 on Windows 11 over the named pipe `\\?\pipe\discord-ipc-0`, with responses captured verbatim. A convenient accident made this possible: **this repository lives on the same Windows PC that runs Discord.**

Testing conditions were genuinely representative — the tests ran against a **live group DM call with two other real participants**, and against a **real incoming one-to-one DM call** placed by a friend during the session. Not a synthetic guild channel standing in for the real thing.

**Still untested, and honestly marked as such throughout:** guild voice channels (never needed — the DM path worked), incoming *group* DM rings (only the 1:1 ring was captured), and long-run token refresh across the 7-day expiry.

---

## 2. Q1 — Can this application legitimately obtain Discord RPC voice scopes?

### **CONFIRMED WORKING.**

A brand-new, unapproved Discord application, authorized by its owner, was granted **all four restricted scopes** — including the umbrella `rpc` scope that community documentation claims is the most restricted of the set.

The literal `AUTHORIZE` response:

```json
{ "cmd": "AUTHORIZE", "data": { "code": "HbNrGpFZ1fGe6Fazg514WsfzGBopnT" }, "evt": null }
```

The token exchange:

```json
{
  "status": 200,
  "scopesGranted": "rpc.voice.read rpc.notifications.read rpc.voice.write rpc",
  "tokenType": "Bearer",
  "expiresIn": 604800,
  "hasRefreshToken": true
}
```

`AUTHENTICATE` then succeeded, returning the application (`pi-controller-probe`, `is_verified: false`, `flags: 0` — i.e. wholly unapproved) and the authorizing user, with:

```json
"expires": "2026-09-14T03:51:03.503000+00:00",
"scopes": ["rpc.voice.read", "rpc", "rpc.notifications.read", "rpc.voice.write"]
```

### This directly contradicts Discord's official documentation

Discord's OAuth2 docs describe every one of these scopes identically — verbatim:

> **`rpc`**: "for local rpc server access, this allows you to control a user's local Discord client — only available to approved partners"
> **`rpc.voice.write`**: "…allows you to update a user's voice settings — only available to approved partners"

The application used here is not a partner and has no approval of any kind. The reverse-engineered community documentation is the accurate source:

> "Unless the application is approved for general RPC access, the `rpc` scope is allowed for the application owner and whitelisted users only" — *Discord Userdoccers*

**The owner exception is real and currently working.** Corroborating prior art: the [Touch Portal Discord Plugin](https://github.com/spdermn02/TouchPortal_Discord_Plugin) instructs every user to create their own application and authorize it, and has operated this way for years.

**But note precisely what this is:** an undocumented allowance that contradicts the vendor's written policy. It is not a contract. See risk #1 in [§9](#9-risks-and-unknowns).

### Practical notes

- No `rpc_token` was needed. The plain `AUTHORIZE` succeeded on the first attempt; the prototype's fallback path never fired.
- Token lifetime is **7 days** (`604800 s`) with a refresh token issued — comfortably survivable for an appliance with a refresh loop.
- `RELATIONSHIP_UPDATE` was rejected with `ERROR 4006: Not authenticated or invalid scope`, confirming that scope enforcement *is* active and the granted set is genuinely bounded — this was not a blanket "everything allowed" grant.

---

## 3. Q2 — Can the Pi reach the PC's Discord at all?

### **CONFIRMED — No. A companion agent on the Windows PC is mandatory.**

```text
> Get-NetTCPConnection -State Listen | Where LocalPort -in 6463..6472
LocalAddress LocalPort OwningProcess
127.0.0.1         6463         18180        <- Discord.exe
```

Direct TCP connection attempts, run **from the PC itself** to eliminate any firewall or routing explanation:

```json
{"label":"loopback (control)",   "host":"127.0.0.1","port":6463,"result":"CONNECTED"}
{"label":"this PC's own LAN IP", "host":"10.0.0.8", "port":6463,"result":"REFUSED/ERROR ECONNREFUSED"}
```

The machine cannot reach its own RPC port via its own LAN address. There is **no supported configuration** exposing this off-box.

### `Origin` is not enforced — the official docs are wrong

Documentation claims: *"we verify the Origin header on connection… You will be instantly disconnected if the Origin does not match."* Measured, decoding actual WebSocket frames after upgrade:

| `Origin` sent | HTTP | First WS frame |
| --- | --- | --- |
| *(omitted entirely)* | `101 upgraded` | `CLOSE 4000 "Invalid Client ID"` |
| `https://streamkit.discord.com` | `101 upgraded` | — |
| `http://evil.example.com` | `101 upgraded` | — |
| `http://192.168.1.50:5000` | `101 upgraded` | `CLOSE 4000 "Invalid Client ID"` |

Every origin upgraded; the only rejection was the deliberately invalid client ID. A non-browser client need not spoof an `Origin`. Moot for the design regardless — **the WebSocket transport is now marked deprecated in Discord's own docs**, so the agent should use the named pipe, which is what all the successful testing used.

---

## 4. Q3 — Can an incoming DM call be detected and answered?

### **CONFIRMED WORKING — both halves, end to end, automatically.**

This was the highest-risk requirement and the one with no documented mechanism. It works.

### 4.1 Detection — `NOTIFICATION_CREATE` fires for calls

Despite the documented payload being message-shaped, an incoming DM call **does** raise `NOTIFICATION_CREATE`. Captured verbatim:

```json
{
  "channel_id": "669304081109745703",
  "message": {
    "id": "1546368968531509268",
    "content": "",
    "type": 3,
    "author": { "id": "668907344385540096", "username": "ooeygooeyeuey", … }
  },
  "icon_url": "https://cdn.discordapp.com/avatars/668907344385540096/….webp?size=128",
  "title": "ooeygooeyeuey",
  "body": "ooeygooeyeuey started a call."
}
```

Three things make this immediately usable:

1. **`message.type === 3` is Discord's `CALL` message type** — a machine-readable discriminator. Ordinary chat messages captured in the same session arrived as `type: 0`, so filtering is reliable and requires no string-matching on `body`.
2. **`channel_id` is the channel to answer on.** No lookup needed.
3. **`author` and `icon_url` give you the caller's name and avatar** — everything the Pi's incoming-call UI needs to render, delivered in the same event.

This **completely removes** the concern that DM channel IDs would have to be hand-registered in advance. The notification supplies the ID. Any caller works, not just pre-registered ones.

### 4.2 Answering — `SELECT_VOICE_CHANNEL` on the ringing channel

The prototype subscribed to `NOTIFICATION_CREATE`, waited while idle, and on receiving a `type: 3` notification immediately issued `SELECT_VOICE_CHANNEL` with the notification's `channel_id`:

```text
[04:02:00] VOICE_CONNECTION_STATUS: DISCONNECTED        <- idle, not in any call
[04:02:02] NOTIFICATION_CREATE type=3 isCall=true from=ooeygooeyeuey
>>> INCOMING CALL detected on 669304081109745703 — answering NOW <<<
[04:02:02] VOICE_CONNECTION_STATUS: CONNECTING
[04:02:03] VOICE_CONNECTION_STATUS: AUTHENTICATING
[04:02:03] VOICE_CONNECTION_STATUS: VOICE_CONNECTING
[04:02:03] VOICE_CONNECTION_STATUS: VOICE_CONNECTED
>>> SELECT_VOICE_CHANNEL -> ok in 40ms
>>> Now in: 669304081109745703 (type=1, guild_id=null) MATCH
>>> Participants: [
  { "id": "668907344385540096", "username": "ooeygooeyeuey", "volume": 100,   "mute": false },
  { "id": "282328198606487552", "username": "grompus_",      "volume": 199.5, "mute": false }
]
```

**The caller was already present in `voice_states` on join.** That is what distinguishes *answering a live ring* from *starting a new call* — the other party was there waiting, and we joined them. Detection-to-connected was under two seconds, with the RPC command itself taking 40 ms.

`type: 1` confirms this was a one-to-one DM, and `guild_id: null` is how the agent distinguishes DM/group-DM calls from guild channels.

### 4.3 The connection state machine

Every join produces a consistent, subscribable sequence — exactly what should drive the Pi's status indicator rather than a spinner:

```text
VOICE_CHANNEL_SELECT {channel_id: null}                    → DISCONNECTED
VOICE_CHANNEL_SELECT {channel_id: "669…", guild_id: null}  → AWAITING_ENDPOINT
   → CONNECTING → AUTHENTICATING → VOICE_CONNECTING → VOICE_CONNECTED
```

`VOICE_CONNECTION_STATUS` also repeats roughly every 5 s while connected, carrying a 20-entry ping history. **The agent should filter this aggressively** — forwarding every one of these to the Pi would be a needless firehose. Send `state` transitions only, plus perhaps `average_ping`.

---

## 5. Capability matrix

Measured, not inferred. `untested` means exactly that — no capability listed here failed.

| Requirement | DM call | Group DM | Guild VC | Notes |
| --- | --- | --- | --- | --- |
| Detect incoming call | **works** | untested | n/a | `NOTIFICATION_CREATE`, `message.type === 3`. Guild VCs never ring. Group DM ring not captured, but the mechanism is channel-type agnostic |
| Answer call | **works** | untested | n/a | 40 ms. Caller present in `voice_states` on join, proving a live ring was joined |
| Join channel by ID | **works** | **works** | untested | `SELECT_VOICE_CHANNEL`. 57 ms rejoining a group DM |
| Leave call | **works** | **works** | untested | `channel_id: null`. 162 ms; `GET_SELECTED_VOICE_CHANNEL` → `null` |
| Self mute / unmute | **works** | **works** | untested | 28 / 25 ms, readback verified. Client-global, so channel type is irrelevant |
| Self deafen / undeafen | **works** | **works** | untested | 54 / 47 ms, readback verified |
| Per-user volume | untested | **works** | untested | 150/200/50/0 all applied exactly. ~5 ms |
| Per-user **local** mute | untested | **works** | untested | Local only — you stop hearing them; they are unaffected |
| List participants | **works** | **works** | untested | `GET_SELECTED_VOICE_CHANNEL` → `voice_states[]` with username, volume, mute, pan, self_mute, self_deaf |
| Speaking indicator | untested | **works** | untested | 100 `SPEAKING_START`/`STOP` events across all 3 participants in 75 s |

Guild VC is untested throughout because **it was never needed** — every requirement was satisfied in DMs. The guild fallback is moot.

### Measured constraints

**1. Volume range is exactly 0–200, enforced server-side.**

```text
volume=150 -> ok, readback=150 MATCH
volume=200 -> ok, readback=200 MATCH
volume=0   -> ok, readback=0   MATCH
volume=250 -> ERROR 4000: child "volume" fails because ["volume" must be less than or equal to 200]
```

Values above 100 are genuinely accepted — the account under test was already sitting at `199.52`.

**2. `SET_USER_VOICE_SETTINGS` only works for users in your current call.**

```text
SET_USER_VOICE_SETTINGS(user not in call) -> ERROR 4010: Invalid user id
```

Per-user volumes cannot be pre-staged before someone joins. The UI must build its participant list from `voice_states` and apply settings reactively, not from a stored roster.

**3. `SET_VOICE_SETTINGS` is *not* aggressively rate limited — this overturns the brief's assumption.**

```text
10 back-to-back calls, no delay: 21 ms total, avg 2 ms per call, 0 errors
```

The hypothesis that a volume slider would need heavy debouncing to survive is **wrong**. Debounce for UI smoothness and to avoid pointless traffic, not to avoid rate limits. The existing 300 ms Spotify volume debounce is more than sufficient; a lighter one would work.

**4. Connection rate limit: 2 per minute** (community-documented; not stress-tested here, but respected throughout testing). This constrains *reconnect* logic — a naive retry loop will lock itself out. Exponential backoff with a floor of ~30 s.

**5. Voice settings are exclusively locked to one app.** Official, verbatim:

> "In the current release, we only support a single modifier of voice settings at a time over RPC. If an app changes voice settings, it will lock voice settings so that other apps connected simultaneously lose the ability to change voice settings."

Not encountered in testing, but if you also run a Stream Deck plugin, Touch Portal, or a soundboard that writes voice settings, they will conflict.

---

## 6. DM vs guild

**Direct answer to "do I have to be in a server?": No. Everything works in DMs and group DMs, including the parts that only exist there.**

The guild fallback was contemplated because DM support was expected to be the weak point. It wasn't. Recorded for completeness:

| | DM / group DM | Guild voice channel |
| --- | --- | --- |
| Ringing / incoming call | **Works** — detected and answered | **Does not exist.** Guild VCs never ring |
| Joining by channel ID | **Confirmed working** | Untested (documented, and Touch Portal's main path) |
| Channel discovery | Not needed — `NOTIFICATION_CREATE` supplies `channel_id` | `GET_GUILDS` → `GET_CHANNELS(guild_id)` |
| Participants / speaking / volume / mute | **All confirmed working** | Expected identical; untested |

**What a guild would gain you:** programmatic channel enumeration (`GET_GUILDS` returned all 14 guilds cleanly). Irrelevant, since DM channel IDs arrive in the notification.

**What it would cost:** the ring. Nobody can *call* you into a guild VC — friends would have to know to join a specific channel, and "incoming call" degrades to "someone is waiting." That is a downgrade of the actual feature.

**Recommendation: build on DMs. Do not use a personal server.**

---

## 7. The rest of the API surface

### 7.1 Discord Bot API — unsuitable, and precisely why

- **Bots cannot join DM or group-DM voice.** Bot voice is guild-only; there is a long-standing [unactioned feature request](https://support.discord.com/hc/en-us/community/posts/360050233291-Allow-bots-to-join-and-start-group-non-group-DM-calls) for exactly this.
- **`PATCH /guilds/{guild.id}/members/{user.id}` with `mute`/`deaf` is a moderation action.** Verbatim: `mute` is "whether the user is muted in voice channels. Will throw a 400 error if the user is not in a voice channel", requiring **`MUTE_MEMBERS`**; `deaf` requires **`DEAFEN_MEMBERS`**. These are moderator permissions and the effect is a **server mute** — the member is silenced *for everyone in the channel*. That is the opposite of requirement 5.
- **Bots cannot control the local client's own mic, deafen state, or per-user output volume.** Client-side audio concepts with no server representation.
- **No bot-accessible notion of answering a call.**

**Conclusion:** the Bot API can observe guild voice state and perform server-side moderation. It cannot deliver requirements 1, 3, 4, or 5.

### 7.2 Local mute vs server mute

| | `SET_USER_VOICE_SETTINGS { mute }` (RPC) | `PATCH /guilds/…/members/… { mute }` (Bot) |
| --- | --- | --- |
| Who stops hearing them | **Only you** | **Everyone in the channel** |
| Visible to that person | No | Yes — they see themselves server-muted |
| Permissions needed | None | `MUTE_MEMBERS` |
| Works in a DM call | **Yes — confirmed** | No — guild only |

Requirement 5 maps to RPC `SET_USER_VOICE_SETTINGS`, confirmed working.

### 7.3 Newer and alternative surfaces

- **Discord Social SDK** — *not relevant.* Launched commercially in 2025 for **in-game** voice and messaging inside game lobbies, aimed at game developers embedding Discord's voice stack into their titles. It does not control the desktop client. Discord's own docs note Rich Presence still works "by directly communicating with a running Discord client through RPC" — complementary, not a replacement.
- **Embedded App SDK / Activities** — *not relevant.* Iframed web apps running *inside* a voice channel, sandboxed; cannot control the host client. Dismissed.
- **Any 2025–2026 surface superseding RPC** — none found. The WebSocket transport deprecation is a narrowing, not a replacement.

### 7.4 Self-bots — prohibited

You will meet this suggestion constantly while researching, because it is what most forum answers recommend. Libraries like `discord.py-self` and `discord.js-selfbot` automate a **user account** using its own token.

**It violates Discord's Terms of Service and risks permanent account termination.** Discord's [official support article](https://support.discord.com/hc/en-us/articles/115002192352-Automated-User-Accounts-Self-Bots) states that automating a normal user account outside the official OAuth2/bot API is forbidden and can result in account termination; cosmetic mitigations such as delays or token rotation do not make a prohibited use compliant.

It is also now entirely unnecessary — **every requirement was achieved through the sanctioned RPC API.** No example code is included and it is not presented as an option.

---

## 8. Recommended architecture

```text
Raspberry Pi                                  Windows PC
┌────────────────────────┐                    ┌──────────────────────────┐
│ Chromium kiosk (React) │                    │  Discord desktop client  │
│          ↕             │                    │          ↕ named pipe    │
│ SpotifyController.Api  │ ←─── LAN WS ─────  │  DiscordAgent (.NET 8)   │
└────────────────────────┘   agent dials out  └──────────────────────────┘
                             bearer token
```

### 8.1 Agent language → **.NET 8**

Node has more prior art, but that advantage is thin: the wire protocol is a 4-byte little-endian opcode, a 4-byte length, and a JSON body. The prototype implements the whole thing in ~120 lines with no dependencies. There is no library leverage to give up.

.NET 8 wins on everything else: `NamedPipeClientStream` handles the pipe natively, it matches the existing backend so DTOs, `IOptions<T>`, `ILogger`, and error-handling idioms are shared, it publishes as a single self-contained executable, and it avoids putting a second toolchain on the PC.

**Recommendation: .NET 8 Worker Service.**

### 8.2 Agent lifecycle → **Scheduled Task at logon, as your user**

The obvious answer is wrong. **Do not use a Windows Service.** Services run as `LocalSystem` in session 0; Discord's named pipe is created by Discord in *your* interactive session and ACL'd to your user. Discord is not running at all when you are logged out, so a service gains nothing and adds a class of "why can't it see the pipe" failures.

| Option | Verdict |
| --- | --- |
| **Scheduled Task, "At log on", restart on failure** | **Recommended.** Correct principal, auto-start, survives crashes, no window |
| Tray app | Useful for a visible re-authorize button; UI work to maintain |
| Startup folder shortcut | No restart-on-failure |

Discord restarts are handled *inside* the agent: reconnect to the pipe with exponential backoff, floor ≥30 s for the 2-connections-per-minute limit.

### 8.3 Pi ↔ agent protocol → **WebSocket, with the agent dialing out to the Pi**

> **Superseded in part (2026-11-27):** this section originally had the agent listening and
> the Pi connecting to it. The implementation reverses that: **the agent connects out to
> the Pi** at `ws://<pi>:5000/api/discord/agent`. That way the PC exposes no listening
> port and needs no firewall rule, which makes §8.4 points 2 and 3 moot. It also puts
> every reconnect loop in the agent, next to its Discord reconnect logic, and an agent
> on a PC waking from sleep simply reconnects. The Pi's existing Kestrel listener hosts
> the endpoint. The case for WebSocket below is unchanged.

Two requirements are inherently push: an incoming ring must arrive unprompted (measured end-to-end in ~2 s, which polling cannot match), and speaking indicators change several times per second — 100 events in 75 seconds in testing. Polling these repeats the mistake `docs/AUDIT.md` P1-5 documents, which cost ~1 request/second against Spotify and eventually a 429.

WebSocket gives bidirectional command + push over one connection, and connection state doubles as agent-health state. SSE would need a second channel for commands; polling is rejected outright.

Keep the existing Spotify polling exactly as it is.

### 8.4 Security and threat model

**State it plainly: this agent grants full control of your PC's Discord to anything that can reach it** — muting you, joining you into calls, and via participant and speaking events, revealing who you talk to and when. It is a microphone-adjacent capability on your main machine.

1. **Shared secret.** High-entropy bearer token generated at install, required on the WebSocket upgrade, compared in constant time. Store via `IOptions<T>`, never in source.
2. **Bind to the LAN interface only.** Never `0.0.0.0` without a firewall rule.
3. **Windows Firewall rule scoped to the Pi's IP.** Highest-value control — reduces the surface from "the whole LAN" to one host.
4. **Never expose to the internet.** No port forwarding, tunnel, or UPnP.
5. **TLS with a self-signed cert pinned on the Pi.** Otherwise the token crosses the LAN in plaintext on every reconnect. Deferrable, but then treat the token as compromised-by-default on an untrusted network.

Residual risk: anyone with the token, or code execution on the Pi, controls your Discord. Proportionate for a home LAN appliance — but it should be an accepted risk, not an unnoticed one.

### 8.5 Failure modes

`docs/AUDIT.md` P0-1 and P0-2 are the lesson: a transient failure must never wedge the UI or leave it silently stale. "Unknown" is acceptable to display; "confidently wrong" is not.

| Failure | Detection | Pi UI must show |
| --- | --- | --- |
| Agent process down | WebSocket connect refused | "Discord agent offline" + retrying. Controls disabled, not hidden |
| Discord client closed | Pipe connect fails; agent stays up and reports it | "Discord not running on the PC" — distinct, because the fix differs |
| PC asleep / off | Connection times out | "PC unreachable" |
| RPC token expired (7 days) | Refresh rejected | "Re-authorize on the PC" — the one state needing physical intervention |
| LAN drop | Heartbeat missed | Reconnecting with backoff; **last known state greyed, never shown as live** |
| Voice settings locked by another app | `SET_VOICE_SETTINGS` error | "Another app controls Discord audio" — otherwise it looks like a silent no-op |

Carried from the audit: reconnection must be unconditional and never gated on believed state (P0-2); the heartbeat loop must never be torn down by a state transition (P0-1).

### 8.6 Where the Discord logic lives

- `SpotifyController.Core` — `IDiscordService`, DTOs (`DiscordCallState`, `DiscordParticipant`, `DiscordVoiceSettings`), `DiscordAgentOptions`, typed `DiscordAgentException`
- `SpotifyController.Infrastructure` — `DiscordAgentClient` implementing `IDiscordService`, owning the WebSocket, reconnection, backoff
- `SpotifyController.Api` — thin `DiscordController`, mirroring `SpotifyControllerBase.ExecuteAsync`'s validate → execute → map-failure shape

**In this solution?** Yes for the Pi-side client — it shares session, configuration, logging, and error-mapping infrastructure. **No for the agent** — it targets a different OS, machine, and deployment lifecycle. It belongs in its own directory (`agent/`), sharing only a small DTO contract via copied record types rather than a shared package.

---

## 9. Risks and unknowns

| # | Risk | Severity | Notes |
| --- | --- | --- | --- |
| 1 | **The app-owner scope exception is undocumented** | **High** | It works today — proven. But Discord's written policy says these scopes need partner approval, so this is behaviour they have never promised and could enforce against at any time, without notice. The appliance would break with `invalid_scope`. There is no contract and no deprecation guarantee. **This is now the top risk.** |
| 2 | **Discord removes or changes RPC** | Medium | Long-lived and widely depended upon, but explicitly a game-integration API. The WebSocket transport was *just* deprecated, showing they do narrow it |
| 3 | **`NOTIFICATION_CREATE` depends on notification settings** | Medium | The event mirrors Discord's desktop notifications. A muted DM, "Do Not Disturb", or suppressed notifications may suppress the event and silently break call detection. **Worth testing before relying on it**, and worth documenting for the user |
| 4 | **Voice-settings exclusive lock** | Medium | Documented and certain; conflicts with any other RPC voice tool |
| 5 | **Group DM rings uncaptured** | Retired | Tested in §14.6: fresh group calls ring like DMs. Rings into a call already in progress are not reported at all |
| 6 | **Token refresh across 7 days unproven** | Low | Standard OAuth2 refresh; handle failure as a recoverable "re-authorize" state, not a crash loop |
| 7 | **Agent is a LAN-exposed control surface** | Low, if controlled | Mitigated by [§8.4](#84-security-and-threat-model); unbounded if skipped |
| 8 | **Guild path untested** | Negligible | Never needed |

---

## 10. Prototype code

Throwaway, in the scratchpad, **not merged into `backend/` or `frontend/`**:

```text
<scratchpad>/discord-probe/
  rpc.js                 Minimal Discord RPC client (named pipe, framing, subscribe)
  probe-transport.js     Q2: pipe handshake + WebSocket Origin tests
  probe-ws-frames.js     Q2: off-box reachability + decoded close frames
  probe-auth.js          Q1: AUTHORIZE / token exchange / AUTHENTICATE
  probe-voice.js         Capability probes (basic/selfmute/ratelimit/listen/join/leave/uservol)
  probe-writes.js        All reversible write tests, guaranteed restore
  probe-rejoin.js        Leave + rejoin
  probe-autoanswer.js    End-to-end: detect ring -> auto-answer
  results-*.json         Captured evidence for every run
```

⚠️ **`token.json` holds a live access token and the client secret.** Delete it, and reset the secret in the developer portal.

---

## 11. Effort estimate and phase breakdown

Phase A (the spike) is **complete** — every gating question is answered.

| Phase | Work | Estimate |
| --- | --- | --- |
| ~~A. Spike~~ | ~~Resolve Q1/Q2/Q3~~ | ✅ **Done** |
| **B. Companion agent** | .NET 8 worker; pipe transport + framing; authorize/refresh/persist token; command surface; event subscriptions with `VOICE_CONNECTION_STATUS` filtering; reconnect with backoff; WebSocket server + bearer auth; scheduled-task installer | **3–4 days** |
| **C. Pi backend integration** | `IDiscordService` + DTOs in Core; `DiscordAgentClient` in Infrastructure; `DiscordController`; WebSocket relay to browser; failure-state mapping | **2 days** |
| **D. Frontend state + services** | `discordService`, `DiscordContext` with `useReducer`, `useDiscord` hook, WebSocket client with reconnect | **1.5 days** |
| **E. UI components** | Incoming-call overlay, in-call sheet, per-user volume list, connection-state indicators | **2–3 days** |
| **F. Hardening** | Every failure mode in [§8.5](#85-failure-modes) exercised deliberately; notification-settings edge case (risk #3); token-expiry path; reducer tests in the existing Vitest suite | **2 days** |
| | **Total remaining** | **~10–13 days part-time** |

---

## 12. UI integration proposal

**Not implemented — proposal only, for approval.**

### 12.1 Incoming call → full-screen overlay

An incoming call is modal and urgent — the one interaction that should interrupt. Threading a persistent call widget into the full-bleed playback design would damage it.

Proposal: a **full-screen overlay** above `PlaybackPage`, reusing the `AnimatedBackground` blur treatment with the caller's avatar as its image source, so it reads as part of the same design language rather than a bolted-on dialog. The notification supplies `icon_url`, `title`, and the author object, so the caller's name and avatar are available the instant it fires — no follow-up fetch. Two large touch targets: **Answer** (`--color-spotify-green`) and **Decline**.

Rejected: a slide-in panel (too easy to miss on a glanceable appliance) and a dedicated route (loses animated-background continuity).

### 12.2 In-call → bottom sheet

Once connected, urgency drops and playback matters again. A **dismissible bottom sheet** in the same visual family as `PlaylistSelector`, holding self-mute, self-deafen, leave, and the participant list. A slim persistent call-status bar remains when dismissed, driven by `VOICE_CONNECTION_STATUS`, so the call is never invisible.

### 12.3 Per-user volume on a small touchscreen

One **row per participant** — avatar, name, a speaking ring around the avatar driven by `SPEAKING_START`/`SPEAKING_STOP`, a local-mute toggle, and volume as a **large stepper with −/+ targets** plus a filled bar.

Steppers beat sliders here: reliable with a fingertip, and they sidestep the drag-vs-server-state reconciliation problem `useVolumeControl` already had to solve (`docs/AUDIT.md` P1-9). Steps of 10 across the confirmed 0–200 range. Since rate limits proved to be a non-issue, a light ~150 ms debounce is ample.

Build the list from `voice_states` reactively — per-user settings **cannot** be applied to someone not yet in the call (`ERROR 4010`).

### 12.4 Conventions to reuse

Tailwind with existing `--color-spotify-green` tokens; `lucide-react` icons (`Phone`, `PhoneOff`, `Mic`, `MicOff`, `Headphones`, `Volume2`); existing `ErrorMessage` and `LoadingSpinner` for agent-offline and connecting states; Context + `useReducer` in a new `DiscordContext` mirroring `PlaybackContext` so the reducer is unit-testable in the existing Vitest suite.

### 12.5 Should Spotify duck or pause on answer?

**Flagged as an option, not assumed.** Desirable — you probably don't want music at full volume during a call — but it changes a working feature, is not in the requirement list, and the right variant is taste: pause and resume, duck to ~20% and restore, or nothing. The wiring is nearly free since both services have volume control. Recommendation: build it behind a setting, default **off**, decide after living with it.

---

## 13. Sources

**Official Discord documentation**

- [RPC](https://docs.discord.com/developers/topics/rpc) — command/event lists, `SELECT_VOICE_CHANNEL` DM support, `SET_USER_VOICE_SETTINGS` 0–200, voice-settings lock, tester allowlist, `Origin` claim, WebSocket deprecation
- [OAuth2](https://docs.discord.com/developers/topics/oauth2) — RPC scope descriptions ("only available to approved partners"), 7-day token lifetime, refresh grant
- [Guild Resource — Modify Guild Member](https://docs.discord.com/developers/resources/guild) — `mute`/`deaf`, `MUTE_MEMBERS`/`DEAFEN_MEMBERS`
- [Automated User Accounts (Self-Bots)](https://support.discord.com/hc/en-us/articles/115002192352-Automated-User-Accounts-Self-Bots) — ToS prohibition
- [Announcing Discord's Social SDK](https://discord.com/blog/announcing-discords-social-sdk-helping-power-your-games-social-experiences)

**Community / reverse-engineered — not official**

- [Userdoccers — OAuth2](https://docs.discord.food/topics/oauth2) — the app-owner exception, **empirically confirmed correct here** where the official docs are not
- [Userdoccers — RPC](https://docs.discord.food/topics/rpc) — 2-connections-per-minute limit, RPC channel object
- [Touch Portal Discord Plugin](https://github.com/spdermn02/TouchPortal_Discord_Plugin) — production prior art
- [discord/discord-api-docs#5750](https://github.com/discord/discord-api-docs/issues/5750) — the `invalid_scope` error a Q1 failure would have produced
- [Allow bots to join DM calls](https://support.discord.com/hc/en-us/community/posts/360050233291-Allow-bots-to-join-and-start-group-non-group-DM-calls) — bot DM-voice limitation

**Measured on this machine, 2026-09-06** — Discord.exe 1.0.9256, Windows 11, against a live group DM and a real incoming DM call. Raw captures in `results-*.json`.

---

## 14. Implementation findings (2026-11-27)

The backend half is built: `agent/` (a Windows worker; see [`agent/README.md`](../agent/README.md)) and the Pi's `DiscordController`, `DiscordAgentLink` and `DiscordStateStore`. It was tested end to end on the PC, with the backend running locally and the agent dialing into it, against a real Discord client and a second real account placing real DM calls. Discord.exe was 1.0.9270.

### 14.1 Measured

| Check | Result |
| --- | --- |
| Authorize (new client secret), store the grant, restart already authorized | **works**. All four scopes granted again under the owner exemption |
| Forced token refresh against Discord's token endpoint | **works**. New grant stored, `AUTHENTICATE` succeeds with it (retires risk 6) |
| Incoming 1:1 ring → Pi state | **works**. About 250 ms from Discord's notification to the Pi's state, which arrives on the browser stream in the same push |
| `POST /api/discord/answer` | **works**. 418 ms round trip; the caller is in `participants` immediately; `VOICE_CONNECTED` follows in about 6 s |
| Caller hangs up while ringing | **detected.** Subscribing to `VOICE_STATE_*` on the *ringing* channel is accepted while idle, and `VOICE_STATE_DELETE` for the caller arrives the moment they hang up. The ring clears about 1 ms later |
| Ring dismissed on the PC's own Discord | **no event.** The caller is still in the channel. The ring is cleared by the 60 s `IncomingCallTimeout` |
| Per-user volume | **works**, about 5 ms per change. 150/200/50 exact; 250 → 200 and −5 → 0 by clamping |
| Per-user local mute, self mute, self deafen | **works**, 16–33 ms per change, confirmed on the browser stream |
| Speaking indicators | **works** for both participants: 8 starts in 15 s from the caller |
| Agent killed | Pi shows `link: lost`, `isStale: true`, keeps the last state greyed, commands get `503 DISCORD_AGENT_UNREACHABLE`. Re-links about 1 s after the agent restarts |
| Backend restarted | The agent logs the drop once and re-dials; re-linked about 1 s after the backend was back |
| Discord quit and reopened | `notRunning` at once; `connecting` once the pipe reappears (polled every 5 s); `ready` 0.4 s later |

### 14.2 Changes to earlier conclusions

- **Risk 3 is confirmed: Do Not Disturb hides incoming calls completely.** With the main account on Do Not Disturb, a ring raised no `NOTIFICATION_CREATE` at all, so the agent had nothing to report. This is now a documented setup requirement. Calls already in progress are unaffected.
- **`SET_USER_VOICE_SETTINGS` for a user not in the call returned success**, not the `4010` measured in §5. The user was a known DM contact; the earlier test probably used an unrelated ID. The `4010 → 409 DISCORD_USER_NOT_IN_CALL` mapping stays for when Discord does refuse.
- **There is no event when a ring stops**, other than the caller leaving (above). The 60 s timeout is the fallback.
- Discord applies `SET_VOICE_SETTINGS { deaf: true }` without reporting `mute: true`, even though deafening implicitly mutes. The UI should treat deafened as muted.

### 14.3 Deployed (2026-11-27)

- The Pi (Debian 12, aarch64) runs the new build. `deploy/setup-discord.sh` generated an
  ECDSA P-256 certificate on the Pi and added a Kestrel HTTPS endpoint on `:5001` for the
  agent, with `DiscordAgent:RequireHttps` on. Measured from the PC:
  - The certificate fingerprint on the wire matches the one the script printed.
  - A plain-HTTP agent upgrade gets `403 DISCORD_AGENT_TLS_REQUIRED`.
  - The kiosk's `http://…:5000` is unchanged.
- The agent is installed as the `DiscordAgent` logon Scheduled Task. It runs
  windowless, and it connected over `wss://raspberrypi.local:5001` with the pinned
  certificate. The link stayed up past both 45 s heartbeat timeouts.
- This closes §8.4 point 5. Points 2–3 (bind and firewall the agent's port) are moot
  because the PC listens on nothing.

### 14.x Starting a call from the Pi (spike, 2026-12-05)

Tested against the developer's second account, signed in on an iPhone.

| Attempt | Result |
| --- | --- |
| `SELECT_VOICE_CHANNEL` on an empty 1:1 DM (`DiscordAgent.exe --call <id>`) | **Joins silently.** Accepted in 11–16 ms and the PC is in the DM's call, but **nobody is rung**: no outgoing ring tone on the PC, nothing on the phone (tried with the phone's Discord in the background and fully closed). Discord rings through a separate REST call (`/channels/{id}/call/ring`) that needs the user's token, and automating a user token is against Discord's terms. Ruled out |
| The same on an empty **group DM** (3 members, all the developer's) | **Same: joins silently**, 281 ms; no tone, no ring |
| Desktop shortcut **Ctrl+'** ("start call in a DM or group") with the DM open | **Rings.** Outgoing ring tone on the PC and a real ring on the phone |
| Automated: `discord://-/channels/@me/<id>` to open the DM, then focus Discord and send Ctrl+' | **Works, once focus is forced.** Plain `AppActivate` fails (Windows' foreground lock), so the keys go nowhere. Tapping Alt (`keybd_event` VK_MENU down/up) then `SetForegroundWindow` brings Discord to the front, and Ctrl+' starts a ringing call |

| `discord://` link alone, Discord already showing a different view | **Takes focus.** Discord comes to the front (an earlier "no focus change" reading was only because Discord was already on that DM) |
| Windows UI Automation, Discord started with `--force-renderer-accessibility` (via `Update.exe --processStart Discord.exe --process-start-args "--force-renderer-accessibility"`) | **Sees everything** (about 500 elements in 0.15 s): DM links carry `https://discord.com/channels/@me/<id>` as their Value, and "Start Voice Call" / "Disconnect" are Invoke-able buttons. **But every Invoke brings Discord to the front**, even Disconnect. Without the flag Discord exposes only its window frame, whatever an AT asks for (WM_GETOBJECT, MSAA walk, UIA root) |

Consequences: calling from the Pi brings Discord to the front on the PC for a moment. It can't work while the PC is locked (no foreground window to type into), so the agent must confirm the call started (it sees its own voice-channel change) and report a failure otherwise.

### 14.4 Kiosk UI (prompt 11)

Built in `frontend/src/{models,services,context,components}/discord*`. State comes only
from the `/api/discord/events` push; commands return 204 and never write state. Verified
on the Pi's touchscreen with a real DM call from a second account:

- The incoming-call screen appeared about 0.2 s after the ring.
- **Answer was tapped on the Pi.** This is the first command sent through the Pi with
  the kiosk's real session.
- Mute, deafen, per-person local mute and leave all worked through the call bar and sheet.
- Stopping the agent showed "Discord agent isn't running on the PC" at once, and the
  status cleared on its own when the agent returned.

Two fixes came out of this test:

- **A caller with Discord's default avatar showed a blank picture.** Their
  `NOTIFICATION_CREATE` `icon_url` is a generic `discord.com/assets/…` image. The agent
  now uses the caller's own avatar and accepts `icon_url` only when it's a real avatar
  link. The frontend also falls back to the caller's initial if any avatar fails to load.
- **Restarting the Pi service took the full 30 s shutdown timeout** whenever the agent
  link or a browser stream was open. Both now end on `ApplicationStopping`, and the agent
  link closes cleanly.

Per-person volume wasn't exercised from the touchscreen; it was verified through the API
in §14.1.

### 14.5 Still untested

The voice-settings lock error's exact wording (risk 4; needs a competing RPC app; matched on "lock" until it is seen), and expiry of the grant over a real 7-day gap (the refresh path itself is proven). Group DM rings (risk 5) are now tested: see §14.6.

### 14.6 Follow-ups after first live use (prompt 12)

Tested live on 2026-11-27 with three accounts: the PC's own, one on a phone, and one on a
laptop, in a shared group DM. Raw RPC logging (`Discord:LogRawEvents`, added for this) and
a Core Audio monitor on the PC recorded what Discord sent and played.

**Being rung into a call already in progress is undetectable.** Discord's
`NOTIFICATION_CREATE` for a call is the "X started a call" message, which is created once,
when the call starts. Three cases were tried, and in each one Discord sent the agent
**no event of any kind**:

- being rung back in after leaving;
- a member pressing **Ring** on someone who was in the call;
- a member pressing **Ring** on someone who never joined it.

This held with Discord minimized and with the group DM open and focused. Fresh calls were
always detected: 5 of 5, DM and group alike. This sits alongside Do Not Disturb as a
documented limit. The kiosk works around it with a **"Call in progress · Join"** chip for
any DM or group call the user left, missed or ignored, kept until its last participant
leaves.

| Finding | Detail |
| --- | --- |
| **`VOICE_STATE_*` and `SPEAKING_*` carry `channel_id`** | Contrary to the earlier assumption that limited the agent to watching one channel. It now subscribes per channel to the current call, the ringing call and every call in progress without the user, and routes events by `channel_id` |
| **Group names** | `GET_SELECTED_VOICE_CHANNEL` and `GET_CHANNEL` return `name: "PI Test"` for a named group and `""` for an unnamed one. The call notification's `title` is `"<caller> (<group name or member list>)"`. The kiosk shows the name, or "Group call · N people". A ring is enriched by `GET_CHANNEL` right after it is raised |
| **Group rings end when everyone has left** | Not only the caller: someone else may have answered |
| **Discord rings for about 30 s** | The ringtone's audio session ran 30.1–31.5 s from the notification, for DM and group rings. `IncomingCallTimeout` went from 60 s to 33 s, checked every 1 s; the Pi now clears within about 2 s of the PC going quiet |
| **Discord's audio is split by process** | Ringtone and sounds play from Chromium's audio-service utility process (`--utility-sub-type=audio.mojom.AudioService`); call voice from the renderer. Seen on every call and ring of the session: the renderer's session was active exactly while in a call, and the audio service's exactly while ringing, including a ring during a call |
| **The ringtone outlives a hang-up by 1.1–1.6 s** | Unmuting at once let that tail be heard, so an ignored call ending unmutes 2 s later |
| **`ISimpleAudioVolume` IID** | Is `87CE5498-68D6-44E5-9215-6DA47EF883D8`. A wrong IID fails QueryInterface with `E_NOINTERFACE` on every session while the other session interfaces succeed, which looks like an access problem |

**Ignore (note 2.4).** There is still no real decline: the RPC has none, and the REST
`stop-ringing` endpoint needs the user's token, which is self-bot automation. The Pi's
button is now **Ignore**. It mutes the audio service's sessions on every output device,
recording the muted keys first so a crash can be undone at the next start. It unmutes on:

- the ring's end;
- 2 s after the ignored call empties;
- joining a call;
- a new ring;
- a Discord disconnect;
- agent shutdown.

Verified live: the PC went silent at once, a message ping was heard about 35 s after the
ring, and Ignore during a group call silenced the second ring while the call's audio
carried on.

**Kiosk.**

- The top-centre call bar is replaced by an overlay-style box at the top left: call name,
  mute, deafen and leave, then up to four rows with speaking rings, mic-muted, deafened
  and muted-for-you icons, then "+N more". Tapping it opens the sheet.
- Spotify errors stack under the box.
- The ring screen names the group.
- The sheet no longer reopens by itself when rejoining a channel it was last open for.

### 14.7 Rings while Discord is focused (2026-11-28)

**A fresh call raises no `NOTIFICATION_CREATE` while the Discord window is focused.**
The event mirrors desktop notifications, and Discord shows none while focused. In the
agent log, the ring left no trace at all, only `VOICE_CHANNEL_SELECT` once the call was
answered on the PC. A ring a minute later with Discord in the background was detected
as usual.

The fix is a second detection path. The agent keeps the last 20 DM and group channels
it has seen a call in (`known-call-channels.json`: learned from rings and from joining a
private call). It holds a `VOICE_STATE_CREATE` subscription on each one while nothing is
going on there. Discord accepts that subscription on a channel with no call. A refused
one (`4005 Invalid channel id`, seen for a deleted test DM) drops the channel. When
someone other than the user joins voice in one of these idle channels, the agent reads
it with `GET_CHANNEL`:

- **The joiner is alone** (a DM, or the first one in a group): the call is starting.
  That rings the Pi, with the caller from the voice state and the name from the read.
- **Others are already in** (a group call that began before the agent was watching):
  no ring. It becomes a call going on without the user.
- **A `NOTIFICATION_CREATE` for a channel that is already ringing** is folded into the
  existing ring, whichever event arrives first.

Verified live: a DM ring with Discord focused now reaches the Pi.

Still not covered: a first-ever caller in a channel the agent has never seen while
Discord is focused. On Do Not Disturb, known channels now ring the Pi even though
Discord stays quiet.
