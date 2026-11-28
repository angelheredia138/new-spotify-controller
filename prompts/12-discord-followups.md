# Discord Call Control — Follow-ups After First Live Use

You are continuing work on the **Spotify Playback Controller** Discord integration. The backend, Windows agent and kiosk UI are **built, deployed and working**. The developer used it for real calls and came back with four notes (§2). This session fixes them.

**Work conservatively:** follow the patterns already in the repo (`prompts/COPILOT_TEMPLATE.md`). Propose a plan per note before building. Verify live on the Pi with real calls; the developer has a second Discord account (`testingforpibot`) and friends in a group chat.

---

## 0. Read first

- `docs/DISCORD_FEASIBILITY.md` **§14**: what was built, measured and fixed, including the Do Not Disturb finding.
- `agent/README.md`: agent setup, the wire contract and known limits.
- `prompts/10-…` (backend) and `prompts/11-…` (UI): the specs the current code implements.
- Key code:
  - `agent/src/DiscordAgent/DiscordSessionService.cs` (events, ring detection, channel watching)
  - `agent/src/DiscordAgent/State/CallStateTracker.cs`
  - `agent/src/DiscordAgent/Rpc/RpcPayloads.cs`
  - `frontend/src/components/discord/*`
  - `frontend/src/context/discordReducer.ts`

## 1. Current state (all on `main`, pushed; last commit `4b74e14`)

| Piece | Where / how |
| --- | --- |
| Pi | `angel@raspberrypi.local` (10.0.0.49), Debian 12 aarch64, passwordless sudo. App in `~/spotify-controller`; systemd `spotify-controller`. Discord settings (token, TLS endpoint on :5001, `RequireHttps`) live in the root-only drop-in `/etc/systemd/system/spotify-controller.service.d/discord.conf` |
| SSH | Deploy key `~/.ssh/id_ed25519_pi` on the PC is authorized on the Pi: `ssh -i ~/.ssh/id_ed25519_pi -o BatchMode=yes angel@raspberrypi.local` |
| Deploy | `bash deploy/build-for-pi.sh`, then `ssh … 'sudo systemctl stop spotify-controller'`, then `tar -C publish -cf - . \| ssh … 'tar -C ~/spotify-controller -xf - && chmod +x ~/spotify-controller/SpotifyController.Api ~/spotify-controller/*.sh && sudo systemctl start spotify-controller'`. A restart takes about 0.35 s now |
| Kiosk | Chromium `--kiosk http://127.0.0.1:5000` in the labwc Wayland session. To relaunch over SSH: `pkill -x chromium` (**not** `pkill -f`, which matches the SSH command itself), then `export XDG_RUNTIME_DIR=/run/user/$(id -u) WAYLAND_DISPLAY=wayland-0 DISPLAY=:0; nohup setsid chromium --noerrdialogs --disable-infobars --password-store=basic --disable-features=LockProfileCookieDatabase --kiosk http://127.0.0.1:5000 >/tmp/kiosk.log 2>&1 </dev/null &`. Screenshot: `XDG_RUNTIME_DIR=… WAYLAND_DISPLAY=wayland-0 grim /tmp/screen.png`, then `scp` it back and view it. To inspect page state, relaunch temporarily with `--remote-debugging-port=9222 --remote-debugging-address=127.0.0.1`, tunnel with `ssh -L 9223:127.0.0.1:9222`, drive it over CDP, then relaunch normally |
| Agent | Logon Scheduled Task `DiscordAgent`, exe in `%LOCALAPPDATA%\DiscordAgent\bin`, logs in `%LOCALAPPDATA%\DiscordAgent\logs\agent-YYYYMMDD.log`. Reinstall after agent changes: `powershell -ExecutionPolicy Bypass -File agent\install\install-agent.ps1`. Secrets are in the gitignored `agent/src/DiscordAgent/appsettings.Local.json`; **never commit or print them** |
| Session gate | `/api/discord/*` requires the kiosk's Spotify session cookie. Turning the gate off for testing was refused by the safety classifier, twice. Test through the kiosk itself (CDP), or through real taps |
| Tests | `dotnet test agent` (56), `dotnet test backend` (104), `npm test` in `frontend` (35). Frontend lint has **6 errors that predate this work**, in files the Discord work didn't touch; keep new code lint-clean |

## 2. The developer's notes — fix these

### 2.1 Group-call rings are inconsistent ⚠️ (highest priority)

> "when going from an individual call to a gc it worked, but then i left, and got called (rung) from gc and nothing happened"

**Evidence** from `agent-20261127.log`; the group DM is `858526043277885450`:
- Rings **were** detected at 14:55:53 and 14:57:09, both fresh calls started by `ooeygooeyeuey`.
- The developer left at 14:56:11 and was rung back into the **still-running** call. **No `Incoming call` was logged**, and the PC rejoined at 14:56:20.

**Leading hypothesis (unverified):** ring detection keys on `NOTIFICATION_CREATE` with `message.type == 3`, the "X started a call" message. That message is created **once, when a call starts**. Being rung into a call that is *already in progress* (re-ring after leaving, or a member pressing "Ring" later) creates no new message, so no notification and no event. So any ring into an existing call is invisible.

**To investigate:**
1. **Reproduce** both cases while logging every RPC event at Debug (add a temporary raw-event log).
   - A fresh group call: is it detected?
   - A re-ring into an ongoing call: is anything received at all?
2. **Look for another signal.** Is there any RPC event or state change on a re-ring? The community RPC docs (docs.discord.food/topics/rpc) list no call or ring event. Consider:
   - keeping per-channel `VOICE_STATE_*` subscriptions on recently active DM and group-DM channels to notice "a call exists here while I'm not in it". Note that `VOICE_STATE_*` payloads don't carry the channel ID, which is why only one channel is watched today; a second RPC connection is one way around that, mindful of the 2-connections-per-minute limit;
   - `GET_CHANNEL` polling of known group DMs for `voice_states` (with care for polling cost, audit P1-5).
3. If it truly can't be detected, **say so plainly** and document it as a limit alongside Do Not Disturb.

### 2.2 The call bar shows everyone's names; use the group's name

> "TOO LONG NAMES … (ooeygooeyeuey, Swift) im in a gc, it should just say the GC Name"

`CallBar.tsx` joins the other participants' names. Use `call.name` for group DMs.
- **Verify** that `GET_SELECTED_VOICE_CHANNEL` actually returns `name` for a group DM. An unnamed group DM may come back empty, and Discord then shows the members' names itself.
- **Fallback:** "Group call · N people". Keep the single name for 1:1 DMs.
- **Truncate** cleanly at kiosk width (800×480).

### 2.3 A Discord-overlay-style participant panel

> "more discord overlayey … in the top left of my pi, i want the names of the people in the call, if they are muted a muted symbol, etc … in its own box so that i can click the box and then it pulls up that same modal"

While in a call, show a compact **top-left box** that works like Discord's in-game overlay:
- one row per participant: small avatar with the speaking ring, name, mic-muted and deafened icons, and "muted for you";
- **tap the box to open the existing `CallSheet`**.

Decide with the developer:
- whether it **replaces** the top-center call bar or sits beside it;
- what happens to the playback page's top-left error slot;
- how many rows to show before collapsing ("+3 more").

Data is already in `DiscordParticipant`: `isSelfMuted`, `isSelfDeafened`, `isMuted`, `isSpeaking`.

### 2.4 Declining a call cleanly

> "my friend recommend just quitting out of discord, and restarting it? … i want a clean way to decline a call, how is that not possible?"

**What is established (don't re-research):**
- **Discord's local RPC has no decline or stop-ringing command.** Every command in the community docs was checked.
- The only real decline is `POST /channels/{id}/call/stop-ringing`, a REST endpoint that needs the user's own token. That is self-bot automation, a **ToS violation**, and is off the table.
- **Pressing Escape in the Discord window does decline.** It was verified live at about 7 s, but only by focusing Discord, which would yank the developer out of a fullscreen game. A background `PostMessage` Escape did **not** work. The developer rejected the focus approach.
- **Decline currently** clears the Pi's overlay only; the PC keeps ringing.
- **With Do Not Disturb on**, the agent never sees a ring at all.

**Candidate approaches to present, with trade-offs, then build the one chosen:**

| Approach | What it does | Status |
| --- | --- | --- |
| **A. Mute Discord's Windows audio session while ringing** | "Ignore" clears the Pi screen and silences the PC, via Core Audio `ISimpleAudioVolume.SetMute` on `Discord.exe` sessions (the Volume Mixer per-app mute). It unmutes when the ring ends (answer, caller left, timeout), and is skipped if already in a call. The caller still hears ringing | **Probe written, not yet confirmed live**: `%TEMP%\claude\…\scratchpad\mute-probe.ps1` (may be gone; it is simple to recreate). It listed two Discord audio sessions. Confirm that muting silences the ringtone. In the agent, implement it via COM interop or NAudio |
| **B. Quit and restart Discord** (the friend's idea) | The PC ringing stops for certain | Heavy: about 10–20 s of Discord being gone; the agent sees `notRunning` and reconnects (fine, its 30 s floor applies); it loses unsaved drafts; and whether it **declines** for the caller, rather than the call ringing out, is untested |
| **C. Focus Discord + Escape** | A true decline | Works, but rejected because of games |
| **D. Join, then leave instantly** | Stops the ring on both sides | Rejected: the developer doesn't want to join to decline |

A sensible default to propose is **A as "Ignore"**, with B optional behind a confirm. Explain clearly **why** a true decline isn't possible: Discord exposes no call control to third-party apps beyond join and leave, by design.

## 3. Process

1. Read §0. Confirm the build and tests are green.
2. **Propose a plan for 2.1–2.4 and stop for approval** (COPILOT_TEMPLATE Phase 1). Raise the open questions in 2.3 and 2.4.
3. Implement in small, build-verified steps. Deploy to the Pi, test with real calls, take screenshots.
4. Update `docs/DISCORD_FEASIBILITY.md` §14 with findings, especially the outcome of 2.1. Then commit and push **straight to `main`**; the developer doesn't want PRs.

**If uncertain about any decision: ask, don't assume.**
