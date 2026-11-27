# Spotify Controller

A full-stack Spotify remote control built with React (TypeScript) and a C# .NET 8 Web API backend. Designed to run on a Raspberry Pi to remotely manage Spotify playback on a main PC via Spotify Connect.

## Features

- **Spotify OAuth Authentication** — Full Authorization Code flow with CSRF protection, httpOnly session cookies, and transparent server-side token refresh.
- **Playback Controls** — Play, pause, skip next/previous, restart track, seek to position, and toggle shuffle.
- **Volume Control** — Optimistic UI slider with 300 ms debounce, mute/unmute with volume restore, and automatic rollback on API error.
- **Now Playing** — Displays current track info (album art, artist image) with an animated blurred background that swipes directionally on track change.
- **Progress Bar** — Smooth ~50 ms repaint of a position derived from a `performance.now()` anchor, re-anchored by a continuous backend sync. Track transitions are detected from the server's `trackId`.
- **Playlist Management** — Browse user playlists with cover images and switch playback to a different playlist.
- **Device Awareness** — Fetch available Spotify Connect devices and transfer playback to one.
- **Durable Session** — The refresh token is persisted encrypted on disk, so a restart or a reboot comes back already authenticated.
- **User Profile** — View logged-in user info with logout support.
- **Discord Call Control** *(optional)*:
  - A full-screen incoming-call screen for DM and group-DM calls, with Answer and Decline.
  - A call bar and sheet with mute, deafen and leave.
  - Per-person volume (−/+ steppers, 0–200%) and local mute.
  - Live speaking rings.
  - A distinct status for each failure: agent off, PC asleep, Discord closed, re-authorize needed.

  It runs through a small agent on the PC ([`agent/`](agent/README.md)).

## Tech Stack

| Layer            | Technologies                                                                   |
| ---------------- | ------------------------------------------------------------------------------ |
| **Frontend**     | React 19, TypeScript 5.9, Vite 7, Tailwind CSS 4, React Router 7, Lucide React |
| **Backend**      | ASP.NET Core 8 Web API, C#                                                     |
| **Architecture** | Clean Architecture — **Api** · **Core** · **Infrastructure**                   |
| **Session**      | In-memory store with an encrypted on-disk token store, httpOnly cookies        |
| **HTTP**         | `IHttpClientFactory` with typed clients + standard resilience handler          |
| **Tests**        | xUnit (backend) · Vitest (frontend reducer)                                    |

## Architecture

```
new-spotify-controller/
├── backend/
│   ├── SpotifyController.sln
│   └── src/
│       ├── SpotifyController.Api/            <- Controllers, middleware, CORS, Program.cs
│       ├── SpotifyController.Core/           <- Interfaces, DTOs, config models, exceptions
│       └── SpotifyController.Infrastructure/ <- Service implementations, session store
│   └── tests/
│       └── SpotifyController.Tests/          <- xUnit: session lifetime, refresh, parsing
│
├── deploy/
│   ├── build-for-pi.sh             <- One-command build for Raspberry Pi
│   ├── setup-pi.sh                 <- Systemd service + kiosk installer
│   ├── spotify-controller.service  <- Systemd unit file
│   └── spotify-kiosk.desktop       <- Chromium kiosk autostart entry
│
├── frontend/
│   └── src/
│       ├── components/
│       │   ├── playback/  <- AnimatedBackground, NowPlaying, PlaybackControls,
│       │   │                 PlaylistSelector, ProgressBar, UserHeader, VolumeControl
│       │   ├── ErrorMessage.tsx
│       │   └── LoadingSpinner.tsx
│       ├── context/       <- AuthContext, PlaybackContext (useReducer-based)
│       ├── hooks/         <- useAuth, usePlayback, useProgressTimer, useVolumeControl
│       ├── models/        <- TypeScript interfaces matching backend DTOs
│       ├── pages/         <- LoginPage, CallbackPage, PlaybackPage
│       ├── services/      <- authService, spotifyService, apiError
│       └── utils/         <- formatTime, preloadImage, progress
│
├── docs/
│   └── AUDIT.md           <- Full codebase audit: findings, root causes, priorities
├── prompts/               <- Copilot prompt templates used during development
└── README.md
```

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js](https://nodejs.org/) (v20+)
- A [Spotify Developer](https://developer.spotify.com/dashboard) application

## Setup

### 1. Clone the repository

```bash
git clone https://github.com/angelheredia138/new-spotify-controller.git
cd new-spotify-controller
```

### 2. Configure Spotify credentials

#### Backend

Edit `backend/src/SpotifyController.Api/appsettings.Development.json`:

```json
{
  "Spotify": {
    "ClientId": "YOUR_SPOTIFY_CLIENT_ID",
    "ClientSecret": "YOUR_SPOTIFY_CLIENT_SECRET",
    "RedirectUri": "http://127.0.0.1:5173/callback"
  }
}
```

> **Important:** Add `http://127.0.0.1:5173/callback` as a Redirect URI in your [Spotify Developer Dashboard](https://developer.spotify.com/dashboard) app settings. Spotify no longer allows `localhost` — use the loopback IP `127.0.0.1` instead.

#### Frontend

Copy the example env file (default values should work as-is):

```bash
cp frontend/.env.example frontend/.env
```

The `.env` file contains:

```
VITE_API_BASE_URL=http://127.0.0.1:5000
```

### 3. Run the backend

```bash
cd backend/src/SpotifyController.Api
dotnet run
```

The API starts on `http://localhost:5000`.

### 4. Run the frontend

In a separate terminal:

```bash
cd frontend
npm install
npm run dev
```

The app starts on `http://127.0.0.1:5173`.

### 5. Open the app

Navigate to `http://127.0.0.1:5173` in your browser. Click **Login with Spotify** to authenticate.

## Tests

```bash
# Backend — session lifetime, refresh error handling, Spotify response parsing
cd backend && dotnet test

# Discord agent — IPC framing, call detection, state tracking, reconnect pacing
cd agent && dotnet test

# Frontend — playback reducer: track transitions, ads, command suppression, progress
cd frontend && npm test
```

## API Endpoints

### Auth

| Method | Route                 | Auth | Description                        |
| ------ | --------------------- | ---- | ---------------------------------- |
| `GET`  | `/api/auth/login-url` | No   | Get Spotify authorize URL          |
| `POST` | `/api/auth/callback`  | No   | Exchange auth code for session     |
| `GET`  | `/api/auth/me`        | Yes  | Get current user's Spotify profile |
| `POST` | `/api/auth/logout`    | Yes  | Clear session                      |

### Playback

| Method | Route                             | Auth | Description                                            |
| ------ | --------------------------------- | ---- | ------------------------------------------------------ |
| `GET`  | `/api/playback/snapshot`          | Yes  | **State + current track in one call — what the app polls** |
| `GET`  | `/api/playback/state`             | Yes  | Get current playback state (204 if idle)               |
| `GET`  | `/api/playback/currently-playing` | Yes  | Get current track metadata (204 if idle)               |
| `PUT`  | `/api/playback/play`              | Yes  | Resume playback                                        |
| `PUT`  | `/api/playback/pause`             | Yes  | Pause playback                                         |
| `POST` | `/api/playback/next`              | Yes  | Skip to next track                                     |
| `POST` | `/api/playback/previous`          | Yes  | Skip to previous track                                 |
| `PUT`  | `/api/playback/restart`           | Yes  | Restart current track (seek to 0)                      |
| `PUT`  | `/api/playback/seek`              | Yes  | Seek to position (`?positionMs=`)                      |
| `PUT`  | `/api/playback/volume`            | Yes  | Set volume level (`?volumePercent=`)                   |
| `PUT`  | `/api/playback/shuffle`           | Yes  | Toggle shuffle mode                                    |
| `GET`  | `/api/playback/devices`           | Yes  | List available devices                                 |
| `PUT`  | `/api/playback/transfer`          | Yes  | Move playback to a device (body: `{ deviceId, play }`) |
| `PUT`  | `/api/playback/playlist`          | Yes  | Switch playback to a playlist (body: `{ playlistId }`) |

Every command above also accepts an optional `?deviceId=` to target a specific Spotify
Connect device. Omitted, Spotify applies the command to whichever device is active.

### Playlists

| Method | Route                       | Auth | Description                |
| ------ | --------------------------- | ---- | -------------------------- |
| `GET`  | `/api/playlists`            | Yes  | Get user's playlists       |
| `GET`  | `/api/playlists/{id}/image` | Yes  | Get playlist cover art URL |

### Discord

Call control for Discord DM and group-DM calls, carried out by the agent on the PC
([`agent/README.md`](agent/README.md)). Off unless `DiscordAgent:Enabled` is set. Every
failure has a stable `code`: `DISCORD_AGENT_OFFLINE`, `DISCORD_AGENT_UNREACHABLE`,
`DISCORD_NOT_RUNNING`, `DISCORD_REAUTH_REQUIRED` (503), `DISCORD_USER_NOT_IN_CALL`,
`DISCORD_VOICE_SETTINGS_LOCKED` (409) and so on.

| Method | Route                                         | Auth   | Description                                                |
| ------ | --------------------------------------------- | ------ | ---------------------------------------------------------- |
| `GET`  | `/api/discord/state`                          | Yes    | Call, participants, ringing call, agent status, `isStale`  |
| `POST` | `/api/discord/answer`                         | Yes    | Join a call (body: `{ channelId }`)                        |
| `POST` | `/api/discord/leave`                          | Yes    | Hang up                                                    |
| `POST` | `/api/discord/incoming/dismiss`               | Yes    | Stop showing a ring without joining                        |
| `PUT`  | `/api/discord/self/mute`                      | Yes    | Self mute (`?value=true\|false`)                           |
| `PUT`  | `/api/discord/self/deafen`                    | Yes    | Self deafen (`?value=`)                                    |
| `PUT`  | `/api/discord/participants/{userId}/volume`   | Yes    | Per-person volume, 0–200, clamped (`?value=`)              |
| `PUT`  | `/api/discord/participants/{userId}/mute`     | Yes    | Per-person **local** mute (`?value=`)                      |
| `WS`   | `/api/discord/events`                         | Yes    | Pushes `{ type: "state", state }` on connect and on change |
| `WS`   | `/api/discord/agent`                          | Bearer | The agent's inbound link                                   |

### Health

| Method | Route         | Auth | Description  |
| ------ | ------------- | ---- | ------------ |
| `GET`  | `/api/health` | No   | Health check |

## Auth Flow

1. App loads -> `AuthContext` checks `GET /api/auth/me`
2. No session -> `LoginPage` shown
3. User clicks **Login with Spotify** -> `GET /api/auth/login-url` -> redirect to Spotify
4. Spotify authenticates -> redirects to `/callback?code=XXX`
5. `CallbackPage` extracts code -> `POST /api/auth/callback { code }`
6. Backend exchanges code for tokens, stores them server-side, sets httpOnly cookie
7. Frontend redirects to the authenticated `PlaybackPage` at `/`
8. Subsequent requests include the session cookie automatically
9. Token refresh is handled transparently by the backend

> **Origin constraint:** the `oauth_state` CSRF cookie is set on whichever host the browser used to reach the app. Because `RedirectUri` is a single fixed value, the origin you browse from and the origin Spotify redirects to must be identical — otherwise state validation fails with "Invalid OAuth state". In practice this means login only works from the origin registered in your Spotify Developer Dashboard. The state cookie lasts 30 minutes; expiring is reported separately from a genuine mismatch.

## Design Decisions

- **Session** — httpOnly cookie that persists across page refreshes; tokens never leave the server. The cookie's lifetime and the server-side session's idle timeout are the same 30 days, and both are tracked entirely separately from the Spotify access token's one-hour life.
- **Token persistence** — The refresh token is written to `data/session.dat`, encrypted with ASP.NET Core Data Protection, and rehydrated at startup.
- **OAuth flow** — Standard Authorization Code (confidential client — backend holds `client_secret`).
- **API proxy** — All Spotify API calls go through the backend; the frontend never contacts Spotify directly.
- **Rate limiting** — `SpotifyRateLimitException` carries Spotify's `Retry-After`; the backend returns 429 with the header and the client suspends polling for that long, doubling the wait on each consecutive 429.
- **Typed failures** — `SpotifyApiException` carries the status and Spotify's `reason`, so a routine `404 NO_ACTIVE_DEVICE` is answered with `409 Conflict` instead of being mistaken for an expired token. A session is destroyed only when Spotify answers a refresh with `400 invalid_grant`; everything else returns `503` and leaves the session intact.
- **Polling** — One `GET /api/playback/snapshot` per interval (3 s while playing, 9 s while idle), backed by a single Spotify call. Artist artwork is cached server-side for an hour.
- **Optimistic updates** — Volume and shuffle toggle update the UI instantly, then reconcile with the API.
- **Base controller** — every authenticated action is a few lines delegating to `SpotifyControllerBase.ExecuteAsync`, which handles validate -> execute -> refresh-and-retry-once-on-401 -> map failure to status code. Token refresh is serialised per session by a semaphore, so the client's parallel requests produce exactly one call to Spotify's token endpoint.
- **Context + Reducer** — `AuthContext` and `PlaybackContext` use `useReducer` for predictable state management, consumed via custom hooks.

## Spotify Scopes

The application requests the following OAuth scopes:

`user-read-playback-state` · `user-modify-playback-state` · `streaming` · `playlist-read-private` · `playlist-read-collaborative` · `user-read-currently-playing`

## Deploying to Raspberry Pi

The app can be deployed to a Raspberry Pi as a self-contained kiosk that auto-starts on boot.

### Requirements

- Raspberry Pi 4/5 running **64-bit** Raspberry Pi OS (aarch64)
- SSH enabled on the Pi
- Chromium installed (included with Raspberry Pi OS Desktop)

### 1. Build for the Pi

From your development machine (macOS/Linux):

```bash
./deploy/build-for-pi.sh              # defaults to linux-arm64
# or for 32-bit Pi OS:
./deploy/build-for-pi.sh linux-arm
```

This builds the frontend, publishes a self-contained .NET backend, and bundles the deploy scripts into the `publish/` folder.

### 2. Copy to the Pi

```bash
scp -r publish/* angel@raspberrypi.local:~/spotify-controller/
```

### 3. Configure Spotify credentials

On the Pi, edit `~/spotify-controller/appsettings.Production.json`:

```json
{
  "Spotify": {
    "ClientId": "YOUR_SPOTIFY_CLIENT_ID",
    "ClientSecret": "YOUR_SPOTIFY_CLIENT_SECRET",
    "RedirectUri": "http://127.0.0.1:5000/callback"
  }
}
```

> **Important:** In your [Spotify Developer Dashboard](https://developer.spotify.com/dashboard), add `http://127.0.0.1:5000/callback` as a Redirect URI. Spotify requires loopback IP literals (`127.0.0.1`) for HTTP — `localhost` is not allowed.

### 4. Run the setup script

```bash
cd ~/spotify-controller && sudo bash setup-pi.sh
```

This will:

- Make the binary executable
- Install and enable a **systemd service** (`spotify-controller.service`) that auto-starts the backend on boot
- Optionally install a **Chromium kiosk** autostart entry that launches the app fullscreen on login

### 5. Reboot

```bash
sudo reboot
```

The app will be available at `http://127.0.0.1:5000` on the Pi.

> **LAN access.** The systemd unit sets `Environment=ASPNETCORE_URLS=http://0.0.0.0:5000`, so the UI is reachable from other devices at `http://<pi-ip>:5000`. Verify with `curl http://<pi-ip>:5000/api/health` from another machine.
>
> **But logging in only works from the Pi itself.** The OAuth redirect URI is a single fixed origin, `http://127.0.0.1:5000/callback`, and the `oauth_state` cookie is set on whichever host the browser used — so browsing from `<pi-ip>` and being redirected to `127.0.0.1` fails state validation every time. This is not a bug that can be worked around: Spotify requires HTTPS for any non-loopback redirect URI, so `http://<pi-ip>:5000/callback` cannot be registered in the dashboard at all. Log in once on the Pi; other devices can then watch and control it.

### Optional: Discord call control

This needs the Windows agent on the PC; full steps are in [`agent/README.md`](agent/README.md).
In short, on the Pi:

```bash
echo "<agent token>" | sudo bash ~/spotify-controller/setup-discord.sh
```

Then, on the PC, put the URL and certificate fingerprint it prints into the agent's
`appsettings.Local.json` and run `agent\install\install-agent.ps1`. The script adds an
HTTPS endpoint on `:5001` that only the agent uses. The kiosk keeps `http://127.0.0.1:5000`.
The token and certificate settings live in the root-only drop-in
`/etc/systemd/system/spotify-controller.service.d/discord.conf`, so redeploying with
`scp` doesn't touch them.

### Session persistence

The refresh token is stored in `data/session.dat` next to the binary, encrypted with ASP.NET Core Data Protection. The encryption key ring lives beside it in `data/keys/` — both are created with owner-only permissions.

Because it is persisted, a `systemctl restart` or a full reboot comes back **already authenticated**, with no login prompt.

- **To force a fresh login:** `sudo systemctl stop spotify-controller && rm -rf ~/spotify-controller/data && sudo systemctl start spotify-controller`
- **Do not copy `data/` between machines** — the key ring is machine-local in effect, and a store that cannot be decrypted is simply ignored (logged as a warning, starts clean).
- The location is configurable via the `Session` section of `appsettings.Production.json` (`DataDirectory`, `TokenStoreFileName`, `IdleTimeoutDays`).

### Updating the deployment

When you make changes, rebuild and redeploy:

```bash
# On your dev machine:
./deploy/build-for-pi.sh

# Stop the service on the Pi first (via SSH):
ssh angel@raspberrypi.local 'sudo systemctl stop spotify-controller'

# Copy the new build:
scp -r publish/* angel@raspberrypi.local:~/spotify-controller/

# Restart on the Pi:
ssh angel@raspberrypi.local 'chmod +x ~/spotify-controller/SpotifyController.Api && sudo systemctl start spotify-controller'
```

> **Tip:** Always stop the service before copying — if the binary is running, SCP may fail to overwrite it.

### Useful Pi commands

```bash
# Check service status
sudo systemctl status spotify-controller

# View logs
sudo journalctl -u spotify-controller -f

# Stop/start/restart
sudo systemctl stop spotify-controller
sudo systemctl start spotify-controller
sudo systemctl restart spotify-controller
```

## Stability Work

A full audit of the codebase lives in [`docs/AUDIT.md`](docs/AUDIT.md), with root-cause analysis and file/line references. The fixes are specified as work items in [`prompts/08-stability-refactor.md`](prompts/08-stability-refactor.md) and have been applied.

| Symptom | Cause | Fix |
| --- | --- | --- |
| Track finishes and the UI freezes instead of advancing | The end-of-track handler cleared the sync interval as well as the progress tick, and nothing restarted it | The sync loop is mounted for the lifetime of the page and is never stopped by playback state; `isPlaying` only selects the interval. Transitions come from the server's `trackId`. |
| Playback started on the PC is never picked up by the Pi | Polling was gated on `isPlaying`, so a stopped app stopped asking | Polling is unconditional — 3 s active, 9 s idle |
| Logged out roughly every hour | Session cookie had a 1-hour `MaxAge` and was never renewed | 30-day cookie, re-issued once it passes half its life |
| Still logged out every hour after clearing cookies | Server purged sessions on **access token** expiry, discarding the refresh token with them | Session lifetime is an idle timeout in days, tracked separately from token expiry |
| Logged out after every reboot | Sessions lived only in memory | Refresh token persisted encrypted to disk and rehydrated at startup |
| Logged out after a brief Wi-Fi drop | `catch (Exception)` in the refresh path deleted the session on any error, including timeouts | Only `400 invalid_grant` destroys a session; network errors, timeouts, cancellations and Spotify 5xx return `503` and leave it intact |
| Nothing works when the PC's Spotify client is idle | `404 NO_ACTIVE_DEVICE` was misread as an auth failure | Typed `SpotifyApiException`; refresh-and-retry is gated on `401` only, and no-active-device returns `409` with an actionable message |
| Occasional "Failed to sync playback state" | Polling cost 3 Spotify calls every 3 s with no backoff, and `Retry-After` was parsed from `TimeSpan.Seconds` | One call per interval via `/api/playback/snapshot` plus a server-side artist-image cache; `Retry-After` uses `TotalSeconds`; the client backs off exponentially |

### Troubleshooting

**"Login took too long, please try again."**
The `oauth_state` cookie expired. It lasts 30 minutes, measured from opening the login page to completing Spotify's consent screen. Just click login again.

**"Invalid OAuth state. Please try logging in again."**
The browsing origin and the redirect origin disagree. You must reach the app at exactly the origin registered as the redirect URI — `http://127.0.0.1:5000` on the Pi. Browsing from `http://<pi-ip>:5000` or `http://localhost:5000` will fail here every time, because the state cookie was set on a different host. See [Auth Flow](#auth-flow).

**"No active Spotify device — start playback on your PC."**
Spotify has no device to send the command to; the PC's client has idled out. Play something on the PC once and the Pi picks it back up. This does **not** log you out.

**"Rate limited by Spotify, retrying in Ns."**
Spotify returned 429. The app suspends polling for the advertised time and resumes automatically, doubling the wait if it happens again. Nothing to do but wait.

**The kiosk shows a connection-refused page after boot.**
`spotify-kiosk.desktop` polls `/api/health` for up to 60 seconds before launching Chromium, so this should no longer happen. If it does, the backend failed to start — check `sudo systemctl status spotify-controller` and `sudo journalctl -u spotify-controller -n 50`. A missing `Spotify:ClientId` or `ClientSecret` now fails at startup with an explicit message.

**Logged out unexpectedly.**
This should now only happen when Spotify itself revokes the grant (password change, app access removed from your Spotify account). Check the logs for `Spotify rejected the refresh token`. If instead you see `Token refresh failed transiently`, the session was kept and the app will recover on its own.

**Playback state seems stuck.**
Check the backend is reachable: `curl http://127.0.0.1:5000/api/playback/snapshot` from the Pi (expects a 401 without a session cookie). The client polls unconditionally, so a stuck UI now means the backend or the network, not the poller.

## Project Reflections
I've been at my current position for a little less than a year now, and I really wanted to employ the clean architecture and best practices I utilize there in a personal project. I knew Spotify's API was changing, so I figured revisiting an old project of mine would be apt. I also wanted to freshen up my React skills, and also start utilizing GitHub Copilot Agents more, as well as prompt engineering, and overall utilization of AI as a pair programmer. In addition, I wanted to use the SDLC outside of a professional work setting. I just wanted to keep up some good habits, while building fixing something old, and bringing in some new flair about it. I'm trying to be more open about my AI usage, as it's getting more and more normalized. At my job, they just started rolling out Copilot licenses, and demoed this sort of prompt engineering style, so I figured who cares, everyone's doing it. If you got this far in the README, thanks! 
