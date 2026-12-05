# PC Hub — General PC Agent, Any-App Now Playing, and Audio

Read `prompts/13-pc-hub-roadmap.md` first (operational facts, git rules, what's declined).

## Goal

Turn the Windows agent from "Discord only" into the hub's general link to the PC, and use it to make the **Audio** tile real and the now-playing bar app-agnostic.

## What the developer asked for (in their words, roughly)

- "if spotify wasnt open get rid of it entirely": done for Spotify. Now show **what's playing from any app** (YouTube in a browser, etc.). The developer said yes to this.
- **Headphones ⇄ speakers switching: "awesome, i use that a lot".** Top priority on the Audio tile; ideally one tap from home.
- **Master volume.** "i dont use volume mixer much, just a master volume."
- **Per-app mixer:** fine, but "tucked away in a view".

## Current state

- `agent/`: .NET agent running as the Logon Scheduled Task `DiscordAgent`. It keeps one authenticated WebSocket to the Pi (`Transport/PiLink.cs`: certificate pin, token, backoff). The protocol is `AgentProtocol.cs`, mirrored in `backend/src/SpotifyController.Infrastructure/Discord/AgentProtocol.cs`.
- The agent already uses Core Audio for Discord's audio sessions (`Audio/CoreAudioDiscordSessions.cs`, `RingSilencer.cs`). Reuse that plumbing.
- Home screen: `frontend/src/pages/HomePage.tsx`. The now-playing bar (`components/home/NowPlayingTile.tsx`) uses Spotify Web API data from `PlaybackContext`, and its volume slider sets **Spotify's** volume. The Audio tile is a dimmed placeholder (`HubTile`).

## Design questions: propose answers, then ask

1. **Agent shape.** Keep one process and one link to the Pi, and add modules (Media, Audio, later Power/Display) beside Discord. Rename now (`DiscordAgent` → `PcAgent`: project, task, install paths, log folder) or later? Renaming touches the install script and the Scheduled Task; keep it reversible.
2. **Protocol.** Generalise the agent ↔ Pi messages: namespaced commands and state, e.g. `media.*`, `audio.*`. Keep Discord's messages working throughout. The backend probably wants a general "PC state" store beside `DiscordStateStore`.
3. **Now playing from any app.** Windows exposes the active media session through `GlobalSystemMediaTransportControlsSessionManager` (title, artist, artwork thumbnail, play/pause/next/previous). That needs a Windows TFM, e.g. `net8.0-windows10.0.19041.0`. **Spotify is also a session there.** Options:
   - SMTC for everything (simple, but loses seek, playlists and artist images); or
   - SMTC for non-Spotify apps and the Spotify Web API when Spotify is the active session (recommended; keeps the rich player).
   Decide what the home bar shows when both are active.
4. **What the home volume slider controls.** Today it's Spotify's volume; the developer thinks in master volume. Proposal: home slider = **system master volume**; the player page keeps Spotify volume.
5. **Output switching.** Windows has **no public API** to change the default output device. Tools like SoundSwitch use the undocumented `IPolicyConfig` COM interface, which works but is undocumented; say so. The developer has two outputs they flip between. Let them pick the pair once (by device name; consider config first, settings UI later in `19-…`). The tile shows the current one ("Headphones"/"Speakers") and **toggles on tap**.
6. **Mixer view.** Per-app sessions with `ISimpleAudioVolume` (name, icon if cheap, volume, mute), opened from the Audio tile (e.g. long-press, or a small "Mixer" button inside an Audio view).

## Constraints

- When the agent is offline, the PC is asleep, or the PC is off, the tiles must say so clearly, as Discord already does (`DiscordStatus`), and never hang.
- Commands go through the backend with the Spotify session gate, like Discord's.
- The agent must stay light. Push state changes (device changes, volume changes, track changes); avoid polling where Windows offers events (`IMMNotificationClient`, `IAudioEndpointVolumeCallback`, SMTC events).
- Touch-first UI at 800×480. Big targets. Reuse the touch slider variant (`VolumeControl variant="touch"`).

## Process

1. Read the agent (`agent/README.md`, `DiscordSessionService.cs`, `PiLink.cs`, `AgentProtocol.cs`) and the backend's Discord link.
2. **Write a plan answering §Design questions and stop for approval.**
3. Build in small steps: protocol generalisation (no behaviour change) → audio (master volume + output switch) → media (SMTC) → mixer view. Tests at each step (agent, backend, frontend).
4. Reinstall the agent (`agent/install/install-agent.ps1`), deploy to the Pi, verify live: switch outputs from the Pi; play a YouTube video in a browser and see it on the home bar; screenshots.
