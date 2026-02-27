# Spotify Controller

A React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

## Tech Stack

### Frontend

- React 19 + TypeScript
- Vite 7
- Tailwind CSS 4
- React Router DOM 7

### Backend

- C# .NET 8 (ASP.NET Core Web API)
- Clean Architecture (Api / Core / Infrastructure)
- In-memory session management

## Architecture

```
new-spotify-controller/
├── backend/
│   ├── SpotifyController.sln
│   └── src/
│       ├── SpotifyController.Api/           ← Controllers, Program.cs, CORS
│       ├── SpotifyController.Core/          ← Interfaces, DTOs, config models
│       └── SpotifyController.Infrastructure/← Service implementations
│
├── frontend/
│   └── src/
│       ├── components/   ← Reusable UI (LoadingSpinner, ErrorMessage)
│       ├── pages/        ← Route pages (LoginPage, CallbackPage, HomePage)
│       ├── services/     ← API service modules (authService.ts)
│       ├── models/       ← TypeScript interfaces matching backend DTOs
│       ├── hooks/        ← Custom React hooks (useAuth)
│       ├── context/      ← React Context providers (AuthContext)
│       └── utils/        ← Pure utility functions
│
├── prompts/              ← Copilot prompt templates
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

| Method | Route                 | Auth | Description                        |
| ------ | --------------------- | ---- | ---------------------------------- |
| `GET`  | `/api/health`         | No   | Health check                       |
| `GET`  | `/api/auth/login-url` | No   | Get Spotify authorize URL          |
| `POST` | `/api/auth/callback`  | No   | Exchange auth code for session     |
| `GET`  | `/api/auth/me`        | Yes  | Get current user's Spotify profile |
| `POST` | `/api/auth/logout`    | Yes  | Clear session                      |

## Auth Flow

1. App loads -> `AuthContext` checks `GET /api/auth/me`
2. No session -> `LoginPage` shown
3. User clicks "Login with Spotify" -> `GET /api/auth/login-url` -> redirect to Spotify
4. Spotify authenticates -> redirects to `/callback?code=XXX`
5. `CallbackPage` extracts code -> `POST /api/auth/callback { code }`
6. Backend exchanges code for tokens, stores them server-side, sets httpOnly cookie
7. Frontend redirects to authenticated `HomePage`
8. Subsequent requests include the session cookie automatically
9. Token refresh is handled transparently by the backend

## Design Decisions

- **Session**: httpOnly cookie (persists across page refreshes)
- **OAuth flow**: Standard Authorization Code (confidential client — backend holds client_secret)
- **Token storage**: Server-side only (frontend never sees tokens, only session cookie)
- **API calls**: All Spotify API calls go through the backend — frontend never calls Spotify directly
- **JSON naming**: camelCase in API responses (ASP.NET Core default)

## Goals

1. Clean architecture
2. Proper documentation
3. Good practice with React
4. Proper SDLC, creating branches, PRs, etc.
