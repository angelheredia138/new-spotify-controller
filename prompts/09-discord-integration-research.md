# Research — Discord Voice Call Control from a Raspberry Pi Appliance

You are an intelligent iterative co-developer performing a **feasibility research task**. The output of this session is a decision document and a prototype, not production code. Do not write application code into the main projects without explicit approval.

**Work conservatively:** verify claims against primary sources, test empirically where documentation is ambiguous, and clearly separate *confirmed*, *inferred*, and *unverified* in everything you report.

---

## 1. Project context

This repository (`new-spotify-controller`) is a working Spotify remote control:

- **Frontend:** React 19 + TypeScript 5.9 + Vite 7 + Tailwind CSS 4, Context + `useReducer` state.
- **Backend:** ASP.NET Core 8 Web API in Clean Architecture — `SpotifyController.Api` / `.Core` / `.Infrastructure`. Controllers are thin, services depend on interfaces, HTTP goes through typed `HttpClient`, config via `IOptions<T>`.
- **Deployment:** published self-contained for `linux-arm64`, run by systemd on a Raspberry Pi, with Chromium in kiosk mode auto-launching the SPA fullscreen on boot.

Read `README.md`, `docs/AUDIT.md`, and `prompts/COPILOT_TEMPLATE.md` before proposing anything, so your recommendations match the established architecture and conventions.

**The physical topology matters enormously here, so state it plainly:**

| Device | Runs |
| --- | --- |
| Raspberry Pi (touchscreen appliance) | The .NET backend + the Chromium kiosk UI |
| Main Windows PC | Spotify desktop client, **Discord desktop client** |

Spotify works today because the Spotify Web API is a *cloud* service — the Pi calls `api.spotify.com` and Spotify relays commands to the PC. **Do not assume Discord works the same way.** Establishing whether it does is the first research question.

## 2. What the user wants

Sitting at the Pi's touchscreen, without touching the PC:

1. **See that a Discord call is incoming**, and **answer it**.
2. **Leave / hang up** the current call.
3. **Mute and unmute** their own microphone.
4. **Deafen and undeafen** themselves.
5. **Raise and lower the volume of individual people** in the call.
6. Ideally: see who is in the call and who is currently speaking.

**Important:** these are **Discord DM and group-DM calls** — one-to-one and small friend-group calls — not guild (server) voice channels. If the capability set is only achievable inside a guild, that is a legitimate finding and an acceptable fallback (the user is willing to sit in a personal server's voice channel), **but you must say so explicitly and explain exactly which capabilities are lost or gained by that choice.** Do not silently substitute the guild case for the DM case; the difference is the point of the question.

---

## 3. Phase 0 — Three questions that decide viability

Answer these before researching anything else. If Q1 is a hard "no," most of the rest is academic and you should say so immediately rather than producing a long report about an impossible feature.

### Q1 — Can this application legitimately obtain Discord RPC voice scopes?

Discord's RPC scopes (`rpc`, `rpc.voice.read`, `rpc.voice.write`, `rpc.notifications.read`) are understood to be **allowlist-gated**: a normal application cannot request them, and Discord has historically not granted them to new applicants.

The widely-relied-upon exception is that **the owner of an application (and/or members of its team) can authorize restricted scopes against their own account without allowlist approval** — which is how hobby projects, Stream Deck plugins, and soundboard tools work. This user *is* the owner of the application they would create, so this exception, if it still holds, is sufficient for a personal appliance.

**This is the linchpin of the entire project. Verify it empirically, not just from documentation.**

- [ ] Confirm the current state of RPC scope gating in Discord's official developer documentation.
- [ ] Determine whether the app-owner exception still exists as of today.
- [ ] **Test it:** create a Discord application, request `rpc` + `rpc.voice.write` via the RPC `AUTHORIZE` flow against the owner's own account, and report exactly what happens — success, an error code, or an allowlist rejection message. Paste the literal response.
- [ ] Note any recent (2025–2026) policy changes, deprecations, or replacements.

Report the answer as **CONFIRMED WORKING**, **CONFIRMED BLOCKED**, or **UNCERTAIN — here's what I could not determine and why**. Do not soften an uncertain result into a confident one.

### Q2 — Can the Pi reach the PC's Discord at all?

Discord RPC is exposed by the **desktop client** over loopback:

- Named pipe `\\.\pipe\discord-ipc-{0..9}` on Windows
- Unix domain socket `$XDG_RUNTIME_DIR/discord-ipc-{0..9}` (or `/tmp`) on Linux/macOS
- A local WebSocket on ports `6463`–`6472`, i.e. `ws://127.0.0.1:{port}/?v=1&client_id={id}`

All of these are **loopback-bound**. The Discord client is on the PC; the .NET backend is on the Pi. Loopback on one machine is not reachable from another.

- [ ] Confirm the loopback binding — is there *any* supported configuration in which Discord's RPC surface is reachable off-box? (Expected answer: no.)
- [ ] Confirm whether the WebSocket transport validates the `Origin` header, and what values it accepts. This determines whether a non-browser client must spoof an origin.
- [ ] Conclude explicitly: **is a companion agent process on the Windows PC required?** If yes, that becomes the central architectural fact of the design, and Phase 3 must be built around it.

### Q3 — Can an incoming DM call be *detected* and *answered* programmatically?

This is the least documented and highest-risk requirement, so budget real effort here.

- [ ] Is there any documented RPC command to answer a ringing call? (Expected: no such command exists by that name.)
- [ ] Does `SELECT_VOICE_CHANNEL` accept a **DM or group-DM channel ID**, and does calling it on a channel with an active ring join that call? **Test this directly** — it is the single most important empirical result in this research.
- [ ] How can an incoming call be *detected*? Investigate `NOTIFICATION_CREATE` (requires `rpc.notifications.read`), any `CALL_CREATE`/`CALL_UPDATE` events, `VOICE_STATE_CREATE`, and `VOICE_CHANNEL_SELECT`. Report which events actually fire, with captured payloads.
- [ ] If answering a DM call proves impossible, determine precisely what *is* possible for DM calls (can you still leave? mute? adjust per-user volume once already connected?) — a partial capability set is still useful and the user should be told exactly where the line falls.
- [ ] Only then evaluate the guild fallback, and state clearly what changes.

---

## 4. Phase 1 — Map the API surface

Produce a capability map covering every approach, including the ones you rule out. For each, state what it *can* and *cannot* do against the seven user requirements in §2.

### 4.1 Discord Bot API (`discord.com/api`, Gateway + REST)

Expected to be **largely unsuitable**, but document *why* precisely, because it is the first thing most people reach for:

- [ ] Bots can join **guild** voice channels but not DM/group-DM voice. Confirm.
- [ ] `PATCH /guilds/{guild.id}/members/{user.id}` with `mute` / `deaf` performs a **server** mute/deafen of another member — a moderation action affecting everyone's experience of that user. Confirm, and contrast it sharply with a *local* mute, which only affects what you hear.
- [ ] Confirm bots cannot control the local client's own mic state, own deafen state, or per-user output volume — these are client-side concepts with no server representation.
- [ ] Confirm there is no bot-accessible notion of "answering a call."

Conclusion to reach: the Bot API can observe voice state and perform server-side moderation, but cannot deliver requirements 1, 3, 4, or 5 as the user means them.

### 4.2 Discord RPC (local IPC) — the primary candidate

Document the full flow and the relevant command surface. The following are **starting hypotheses from prior knowledge that may be stale — verify each against current documentation and against a live client:**

**Transport and handshake**

- [ ] Connect via named pipe or the `ws://127.0.0.1:{6463-6472}` WebSocket.
- [ ] Handshake with `v` and `client_id`.
- [ ] `AUTHORIZE` → returns an OAuth2 code → exchange at Discord's token endpoint (requires `client_secret`) → `AUTHENTICATE` with the resulting `access_token`.
- [ ] Determine token lifetime and whether refresh works, since this appliance must survive reboots without re-authorizing.

**Commands relevant to the requirements**

| Command | Expected capability | Maps to requirement |
| --- | --- | --- |
| `GET_VOICE_SETTINGS` | Read self mute, deafen, input/output volume, mode | 3, 4 |
| `SET_VOICE_SETTINGS` | Set self `mute`, `deaf`, input/output volume, PTT vs VAD | 3, 4 |
| `SET_USER_VOICE_SETTINGS` | Per-user `volume` (reportedly 0–200), `pan`, local `mute` | 5 |
| `SELECT_VOICE_CHANNEL` | Join a channel; `channel_id: null` disconnects; `force` bypasses confirmation | 1, 2 |
| `GET_SELECTED_VOICE_CHANNEL` | Current channel and its participants | 6 |
| `GET_CHANNEL` | Channel details including voice states | 6 |
| `SUBSCRIBE` / `UNSUBSCRIBE` | Event subscriptions | 1, 6 |

**Events to investigate**

`READY`, `VOICE_SETTINGS_UPDATE`, `VOICE_STATE_CREATE` / `_UPDATE` / `_DELETE`, `VOICE_CONNECTION_STATUS`, `VOICE_CHANNEL_SELECT`, `SPEAKING_START` / `SPEAKING_STOP`, `NOTIFICATION_CREATE`.

**Things to pin down that documentation tends to gloss over**

- [ ] Does `SET_USER_VOICE_SETTINGS` work only for users in your *current* voice channel? What happens otherwise?
- [ ] Confirm the actual volume range and whether values above 100 are accepted.
- [ ] Is `mute` in `SET_USER_VOICE_SETTINGS` a **local** mute (only you stop hearing them)? This distinction matters a great deal to the user and should be stated explicitly in your report.
- [ ] RPC rate limits — `SET_VOICE_SETTINGS` in particular is reported to be aggressively limited. Establish real numbers by testing, since a UI slider will generate rapid calls and will need debouncing.
- [ ] Behaviour when the Discord client is closed, restarted, or updated mid-session. The appliance must degrade gracefully and reconnect.
- [ ] Whether the Discord window must be focused (expected: no).

### 4.3 Newer or alternative surfaces

- [ ] **Discord Social SDK** — evaluate whether it is relevant here or strictly for game integration.
- [ ] **Embedded App SDK / Activities** — almost certainly irrelevant; confirm and dismiss in one line.
- [ ] Any newer official surface introduced in 2025–2026 that supersedes RPC.

### 4.4 Explicitly out of scope — and say why

**Do not research, recommend, prototype, or include self-bots.** Automating a user account with a user token (`discord.py-self`, `discord.js-selfbot`, and similar) violates Discord's Terms of Service and risks permanent account termination.

You will encounter this approach constantly while researching, because it is what most forum answers suggest. Include **one short section** in your report explaining what it is, that it is prohibited, and what the consequence is — so the user recognizes and avoids it when they run into it themselves. Then move on. Do not present it as an option, and do not include example code for it.

---

## 5. Phase 2 — Prototype and verify

Documentation alone is insufficient here; too much of this surface is under-documented. Build the smallest thing that produces real evidence.

- [ ] A throwaway script (Node or .NET — your choice for the prototype) that connects to the local Discord client on the **Windows PC**, authenticates, and exercises each capability.
- [ ] Capture and include **real request/response payloads** for every command you test.
- [ ] Test against a genuine DM call and a genuine group-DM call, not only a guild voice channel.
- [ ] Produce a results table:

```
| Requirement                     | DM call | Group DM | Guild VC | Notes |
| ------------------------------- | ------- | -------- | -------- | ----- |
| Detect incoming call            |         |          |          |       |
| Answer call                     |         |          |          |       |
| Leave call                      |         |          |          |       |
| Self mute / unmute              |         |          |          |       |
| Self deafen / undeafen          |         |          |          |       |
| Per-user volume                 |         |          |          |       |
| Per-user local mute             |         |          |          |       |
| List participants               |         |          |          |       |
| Speaking indicator              |         |          |          |       |
```

Fill every cell with **works / fails / untested**, and never guess. An honest "untested" is far more valuable than an optimistic assumption that costs a day of implementation later.

---

## 6. Phase 3 — Architecture proposal

Assuming Q1 and Q2 land where expected, the shape is:

```
Raspberry Pi                                  Windows PC
┌────────────────────────┐                    ┌──────────────────────────┐
│ Chromium kiosk (React) │                    │  Discord desktop client  │
│          ↕             │                    │          ↕ loopback IPC  │
│ SpotifyController.Api  │ ←── LAN HTTP/WS ──→ │  Companion agent         │
└────────────────────────┘                    └──────────────────────────┘
```

Address each of these:

- [ ] **Agent language and runtime.** .NET 8 matches the existing stack and `NamedPipeClientStream` handles the Windows named pipe cleanly; Node has more prior art for Discord RPC. Recommend one, with reasoning.
- [ ] **Agent lifecycle.** It must start with Windows and survive Discord restarts. Windows Service vs. scheduled task vs. tray app — pick one and justify it.
- [ ] **Pi ↔ agent protocol.** Commands are request/response, but incoming-call notifications and speaking indicators are push. Evaluate WebSocket or SSE against plain polling, and account for the fact that the audit found polling cost to be a real problem on the Spotify side (`docs/AUDIT.md`, P1-5).
- [ ] **Security.** This agent grants control of the PC's Discord to anything on the LAN. Require a shared secret or token, bind to the LAN interface only, never expose it to the internet, and state the threat model plainly.
- [ ] **Failure modes.** Agent down, Discord closed, PC asleep, RPC token expired, LAN drop. The Pi UI must show an honest state for each — and per the lessons in `docs/AUDIT.md`, a transient failure must never leave the UI permanently wedged or silently stale.
- [ ] **Where Discord logic lives in the backend.** Follow the existing Clean Architecture: `IDiscordService` in `Core`, implementation in `Infrastructure`, thin controller in `Api`. Consider whether it belongs in this solution at all or as a sibling project.

---

## 7. Phase 4 — Integration plan for the Pi UI

**Do not implement this.** Produce a proposal for approval.

- [ ] Where does Discord control appear? The playback UI is a deliberate full-bleed design with an animated background and bottom-anchored controls; an incoming call is a *modal, urgent* interaction that does not obviously fit. Propose an approach — overlay, slide-in panel, dedicated route — and justify it against the existing aesthetic.
- [ ] The screen is a small touchscreen. Per-user volume for several participants needs a workable touch layout, not a desktop-style list.
- [ ] Reuse existing conventions: Tailwind with the `--color-spotify-green` theme tokens, `lucide-react` icons, the existing `ErrorMessage` and `LoadingSpinner` components, Context + `useReducer` state.
- [ ] Should Spotify auto-pause or duck when a call is answered? Flag it as an option; do not assume it.
- [ ] Include a rough effort estimate per component.

---

## 8. Deliverables

Write the report to `docs/DISCORD_FEASIBILITY.md`:

1. **Verdict, in the first three sentences.** Is this possible? What is the single biggest risk? What is the recommended path?
2. **Answers to Q1, Q2, Q3**, each labelled confirmed / inferred / unverified.
3. **Capability matrix** from Phase 2, with real payloads as evidence.
4. **DM vs. guild comparison** — a direct answer to "do I have to be in a server?", including what is lost or gained either way.
5. **Recommended architecture** with the diagram and the reasoning behind each choice.
6. **Risks and unknowns**, explicitly including the durability of the app-owner scope exception and the possibility that Discord changes or removes RPC.
7. **UI integration proposal.**
8. **Effort estimate and a suggested phase breakdown.**
9. **Sources** — link every primary source; mark community/reverse-engineered findings as such.

Prototype code goes in a scratch directory, clearly marked as throwaway. Do not merge it into `backend/` or `frontend/`.

## 9. Standing rules

- **Verify before asserting.** Discord's API moves, several of these surfaces are thinly documented, and the hypotheses in §4.2 come from prior knowledge that may be out of date. Treat every one as a claim to test.
- **Distinguish official documentation from community reverse-engineering** everywhere. Both are useful; conflating them is not.
- **Report negative results plainly.** "This does not work and here is the evidence" is a successful outcome for this task. Do not construct a workaround narrative around a capability that simply is not there.
- **Never recommend anything that violates Discord's Terms of Service**, regardless of how commonly it is suggested elsewhere.
- **Stop and report after Phase 0** if Q1 comes back blocked. Do not spend the session designing an architecture for a feature that cannot be authorized.
