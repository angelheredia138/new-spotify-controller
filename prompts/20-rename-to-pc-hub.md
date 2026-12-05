# PC Hub — Rename Everything from "Spotify Controller"

Read `prompts/13-pc-hub-roadmap.md` first. Housekeeping, no new features.

## Status: done 2026-12-05, except the local folder

Code, Pi and agent are renamed and verified (see the roadmap §3). The one step left is
the developer's: renaming the local clone folder. Close VS Code and any Claude Code
session first, then in PowerShell:

```powershell
$repos = "$HOME\github repositories"
Rename-Item "$repos\new-spotify-controller" 'pc-hub'

# Claude Code keys its memory by the folder path; carry it over to the new path.
$projects = "$HOME\.claude\projects"
$old = Join-Path $projects 'c--Users-<you>-github-repositories-new-spotify-controller'
$new = Join-Path $projects 'c--Users-<you>-github-repositories-pc-hub'
New-Item -ItemType Directory -Force $new | Out-Null
Copy-Item -Recurse "$old\memory" $new
```

(`<you>` is the Windows user folder name; the old folder name is visible in
`$HOME\.claude\projects`.) Then reopen VS Code on `github repositories\pc-hub`. Nothing
else points at the clone: the agent runs from `%LOCALAPPDATA%\PcHubAgent`, and the Pi
doesn't know where the repo lives.

## What the developer asked for

- "can we add to the docket renaming file structure and like other stuff, a lot of it is still spotify controller named, this folder we are in for the git hub repo is still spotify controller"

The GitHub repo is already `pc-hub` (2026-12-04). Everything else still says Spotify Controller. **Spotify-specific code keeps "Spotify"** (`SpotifyAuthService`, `SpotifyOptions`, `spotifyService.ts`, the `/media` player). Only the *app's* name changes.

## Inventory (as of 2026-12-05)

| Where | Today | Proposed |
| --- | --- | --- |
| Local clone folder (PC) | `github repositories/new-spotify-controller` | `github repositories/pc-hub` |
| .NET solution and projects | `backend/SpotifyController.sln`, `SpotifyController.Api/.Core/.Infrastructure/.Tests` | `PcHub.sln`, `PcHub.Api/.Core/.Infrastructure/.Tests` |
| Namespaces | `SpotifyController.*` (every backend file) | `PcHub.*` |
| Published binary | `SpotifyController.Api` | `PcHub.Api` |
| Pi app folder | `~/spotify-controller/` (holds `data/`, `contacts/`, `appsettings.Production.json`) | `~/pc-hub/` |
| systemd unit | `spotify-controller.service` (+ `spotify-controller.service.d/` drop-in with the agent token) | `pc-hub.service` |
| Kiosk autostart | `deploy/spotify-kiosk.desktop`, `~/.config/autostart/spotify-kiosk.desktop` | `pc-hub-kiosk.desktop` |
| Deploy scripts | `deploy/build-for-pi.sh`, `setup-pi.sh`, `setup-phone.sh`, `phone-bridge.service` (paths) | follow the new folder and unit |
| PC agent | project `agent/src/DiscordAgent`, Scheduled Task `DiscordAgent`, `%LOCALAPPDATA%\DiscordAgent` | optional: `PcHubAgent` (it carries audio, media, display and power now, not only Discord) |
| README | describes a Spotify controller | rewrite for PC Hub (roadmap §4) |
| Leftovers in the Pi's home | `playback-controller/`, `playback-controller-no-node-modules.tar.gz`, `start_spotify_controller.sh`, `temp-build/`, `token.txt` | ask before deleting anything; `token.txt` may be a secret |

## Gotchas (read before starting)

- **Data Protection application name.** `DependencyInjection.cs` calls `SetApplicationName("SpotifyController")`. The encrypted Spotify session in `data/session.dat` is bound to it: change it and the hub is logged out. **Keep the string** (comment why), or accept one re-login.
- **Session cookie name** `spotify_session` (`AuthConstants`). Renaming it logs the kiosk out once. Fine to keep; it's invisible.
- **Spotify redirect URI** is registered in Spotify's dashboard with the kiosk origin (`http://127.0.0.1:5000/callback`); a folder or service rename doesn't touch it, but a port change would.
- **Pi folder move:** stop the service, `mv ~/spotify-controller ~/pc-hub`, then fix every absolute path: the unit's `WorkingDirectory`/`ExecStart`, the drop-in, `phone-bridge.service` (`__APP_DIR__`), the kiosk autostart, and `Phone:ContactPhotosDirectory` if it was set absolute. `data/` and `contacts/` move with it. Reboot and verify: login survives, texts arrive with photos, settings and theme kept, agent reconnects.
- **Renaming the local folder changes Claude Code's project path.** Its memory lives under `~/.claude/projects/c--Users-hered-github-repositories-new-spotify-controller/`. Copy that folder to the new path's name (`…-pc-hub`) after the move, or sessions start without memory. Do the folder rename **last**, outside a session (close VS Code first).
- **The agent**: renaming the Scheduled Task means re-running `install-agent.ps1` (uninstall the old task first). Its pinned TLS fingerprint and token are unaffected.
- The repo is public: no secrets, MACs, location or contact names in anything committed while moving files.

## Process

1. Present the table; the developer picks what to rename (the agent rename and the Pi cleanup are optional). **Stop for approval.**
2. Rename in the repo with `git mv` so history follows; one commit for the .NET rename (build + all tests green), one for deploy scripts and docs.
3. Migrate the Pi in one sitting with a rollback plan (keep the old unit disabled, not deleted, until verified).
4. Last: the developer renames the local folder; copy the Claude memory folder to match.
