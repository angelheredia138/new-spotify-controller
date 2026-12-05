# PC Hub — Discord Tile, Slim Call Box, and Calling Someone From the Pi

Read `prompts/13-pc-hub-roadmap.md` first, and `prompts/12-discord-followups.md` plus `docs/DISCORD_FEASIBILITY.md` §14 for what Discord's local RPC can and cannot do (no decline, Do Not Disturb hides rings, etc.).

## 1. Slimmer call box (developer's note, 2026-12-04)

Today the top-left `CallBox` (`frontend/src/components/discord/CallBox.tsx`, 240 px) shows the call's name, self mute/deafen/leave buttons, and a row per person. The developer wants it slimmer:

- **Top-left shows only:** the people in the call (avatars with speaking rings, plus their mute/deafen icons) and a **coloured call-health dot** (the existing connecting/live/stale signal). **No call name.**
- **Move the quick mute / deafen / leave buttons out of the corner**, "maybe even move them where the discord tile is". During a call, the home screen's **Discord tile becomes the call controls**: mute, deafen, leave; tap the tile body to open the existing `CallSheet`.
- Tapping the slim box still opens `CallSheet`, which keeps everything (per-user volume and so on).
- **Ask:** on the player page (`/media`) there's no Discord tile. Where do quick controls live there? Probably tap the box → sheet.

## 2. Discord tile when not in a call: call someone

Original ask: "if on the pi i click call x, the call is gonna happen from my computer". The developer **only uses DMs and group chats, no servers**. **No messaging** and **no unread badge** (both declined).

- Discord RPC's `SELECT_VOICE_CHANNEL` is documented as joining a "voice channel, group dm, or dm". Joining a DM/group DM's call should start the call and ring the others. **Unverified: spike it live first**, with the developer's second account (`testingforpibot`).
- Channel ids: the agent already learns DM/group-DM channels from incoming calls and message notifications (`State/KnownCallChannels.cs`). A "recent people/groups" list can come from there (names and avatars from the same payloads). Persisting it on the agent side may be needed.
- UI: the Discord tile opens a small view of recent DMs/groups; tapping one shows a confirm ("Call kit ♡?"), then joins. If the spike shows it doesn't ring, say so plainly and decide with the developer.

## Decision (2026-12-05): no calling from the Pi

Part 2 is **dropped**. Every way that actually rings (Ctrl+', UI Automation on the call button, even a `discord://` link) brings Discord to the front, which would alt-tab the developer out of a game; a silent `SELECT_VOICE_CHANNEL` join rings nobody, in a 1:1 DM or a group DM. Don't re-propose it. Part 1 decisions: on `/media` the slim box opens the call sheet (no buttons there).

## Spike result (2026-12-05)

See `docs/DISCORD_FEASIBILITY.md` §14 "Starting a call from the Pi". In short: `SELECT_VOICE_CHANNEL` joins a DM's call **silently** (no ring). Opening the DM with `discord://-/channels/@me/<id>`, forcing Discord to the front (tap Alt, then `SetForegroundWindow`) and sending **Ctrl+'** places a real, ringing call. The `--call <id>` diagnostic (`CallCommand.cs`) does the silent join.

## Process

1. Spike `SELECT_VOICE_CHANNEL` on a DM and a group DM: does it ring the others? Report.
2. **Plan both parts; stop for approval** (the player-page question, list contents, confirm UX).
3. Build, with tests for the reducer/util logic. Deploy; verify in real calls with screenshots.
