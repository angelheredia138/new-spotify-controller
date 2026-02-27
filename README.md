# Spotify Controller

A full-stack Spotify remote control built with React (TypeScript) and a C# .NET 8 Web API backend. Designed to run on a Raspberry Pi to remotely manage Spotify playback on a main PC via Spotify Connect.

## Features

- **Spotify OAuth Authentication** — Full Authorization Code flow with CSRF protection, httpOnly session cookies, and transparent server-side token refresh.
- **Playback Controls** — Play, pause, skip next/previous, restart track, seek to position, and toggle shuffle.
- **Volume Control** — Optimistic UI slider with 300 ms debounce, mute/unmute with volume restore, and automatic rollback on API error.
- **Now Playing** — Displays current track info (album art, artist image) with an animated blurred background that swipes directionally on track change.
- **Progress Bar** — Smooth 50 ms local tick (using `performance.now()`) paired with a 3-second backend sync to correct drift and detect track transitions.
- **Playlist Management** — Browse user playlists with cover images and switch playback to a different playlist.
- **Device Awareness** — Fetch available Spotify Connect devices.
- **User Profile** — View logged-in user info with logout support.

## Tech Stack

| Layer            | Technologies                                                                   |
| ---------------- | ------------------------------------------------------------------------------ |
| **Frontend**     | React 19, TypeScript 5.9, Vite 7, Tailwind CSS 4, React Router 7, Lucide React |
| **Backend**      | ASP.NET Core 8 Web API, C#                                                     |
| **Architecture** | Clean Architecture — **Api** · **Core** · **Infrastructure**                   |
| **Session**      | Custom in-memory session store with httpOnly cookies                           |
| **HTTP**         | `IHttpClientFactory` with typed clients                                        |

## Architecture

```
new-spotify-controller/
├── backend/
│   ├── SpotifyController.sln
│   └── src/
│       ├── SpotifyController.Api/            <- Controllers, middleware, CORS, Program.cs
│       ├── SpotifyController.Core/           <- Interfaces, DTOs, config models, exceptions
│       └── SpotifyController.Infrastructure/ <- Service implementations, session store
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
│       ├── pages/         <- LoginPage, CallbackPage, HomePage, PlaybackPage
│       ├── services/      <- authService, spotifyService
│       └── utils/         <- formatTime, preloadImage
│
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

## API Endpoints

### Auth

| Method | Route                 | Auth | Description                        |
| ------ | --------------------- | ---- | ---------------------------------- |
| `GET`  | `/api/auth/login-url` | No   | Get Spotify authorize URL          |
| `POST` | `/api/auth/callback`  | No   | Exchange auth code for session     |
| `GET`  | `/api/auth/me`        | Yes  | Get current user's Spotify profile |
| `POST` | `/api/auth/logout`    | Yes  | Clear session                      |

### Playback

| Method | Route                    | Auth | Description                |
| ------ | ------------------------ | ---- | -------------------------- |
| `GET`  | `/api/playback/state`    | Yes  | Get current playback state |
| `POST` | `/api/playback/play`     | Yes  | Resume playback            |
| `POST` | `/api/playback/pause`    | Yes  | Pause playback             |
| `POST` | `/api/playback/next`     | Yes  | Skip to next track         |
| `POST` | `/api/playback/previous` | Yes  | Skip to previous track     |
| `PUT`  | `/api/playback/seek`     | Yes  | Seek to position           |
| `PUT`  | `/api/playback/volume`   | Yes  | Set volume level           |
| `PUT`  | `/api/playback/shuffle`  | Yes  | Toggle shuffle mode        |
| `GET`  | `/api/playback/devices`  | Yes  | List available devices     |

### Playlists

| Method | Route                      | Auth | Description                  |
| ------ | -------------------------- | ---- | ---------------------------- |
| `GET`  | `/api/playlists`           | Yes  | Get user's playlists         |
| `PUT`  | `/api/playlists/{id}/play` | Yes  | Start playback of a playlist |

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
7. Frontend redirects to authenticated `HomePage`
8. Subsequent requests include the session cookie automatically
9. Token refresh is handled transparently by the backend

## Design Decisions

- **Session** — httpOnly cookie that persists across page refreshes; tokens never leave the server.
- **OAuth flow** — Standard Authorization Code (confidential client — backend holds `client_secret`).
- **API proxy** — All Spotify API calls go through the backend; the frontend never contacts Spotify directly.
- **Rate limiting** — Custom `SpotifyRateLimitException` caught at the controller level and translated to proper `Retry-After` responses.
- **Optimistic updates** — Volume and shuffle toggle update the UI instantly, then reconcile with the API.
- **Base controller** — `SpotifyControllerBase` centralizes token validation and transparent retry-on-401 refresh across all endpoints.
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

The app will be available at `http://127.0.0.1:5000` on the Pi, and at `http://<pi-ip>:5000` from other devices on the network.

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

## Project Reflections
I've been at my current position for a little less than a year now, and I really wanted to employ the clean architecture and best practices I utilize there in a personal project. I knew Spotify's API was changing, so I figured revisiting an old project of mine would be apt. I also wanted to freshen up my React skills, and also start utilizing GitHub Copilot Agents more, as well as prompt engineering, and overall utilization of AI as a pair programmer. In addition, I wanted to use the SDLC outside of a professional work setting. I just wanted to keep up some good habits, while building fixing something old, and bringing in some new flair about it. I'm trying to be more open about my AI usage, as it's getting more and more normalized. At my job, they just started rolling out Copilot licenses, and demoed this sort of prompt engineering style, so I figured who cares, everyone's doing it. If you got this far in the README, thanks! 
