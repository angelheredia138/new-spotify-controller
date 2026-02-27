# Feature: Project Scaffold + Auth + Frontend-Backend Communication

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

> **IMPORTANT CONTEXT:** This is a greenfield project. There is no existing code yet — you are establishing the foundational patterns that every future feature will follow. Decisions made here are precedent-setting. Be deliberate.

**Feature Name:**

```
Project Scaffold, Spotify OAuth Authentication, and Frontend ↔ Backend Communication Layer
```

**Acceptance Criteria:**

```
- [ ] Solution structure follows Clean Architecture (Api / Core / Infrastructure)
- [ ] React frontend scaffolded with TypeScript, Vite, and Tailwind CSS
- [ ] Backend exposes health check endpoint that frontend can reach (CORS configured)
- [ ] Spotify OAuth Authorization Code flow implemented end-to-end:
      - Frontend redirects user to Spotify authorize URL (obtained from backend)
      - Spotify redirects back to frontend callback route
      - Frontend sends auth code to backend
      - Backend exchanges code for access + refresh tokens
      - Backend stores tokens securely and returns session info to frontend
      - Frontend stores session state in React Context and conditionally renders auth vs. playback UI
- [ ] Token refresh logic implemented on backend (transparent to frontend)
- [ ] Authenticated API calls work: frontend can call a protected test endpoint (e.g., GET /api/spotify/me) and see the user's Spotify profile
- [ ] Logout clears session
- [ ] Error handling: auth failures, expired tokens, network errors — all surface user-friendly messages
- [ ] Environment-based configuration (no secrets in code, .env / appsettings patterns established)
- [ ] Both projects build and run cleanly with a single README explaining setup
```

**Developer Notes:**

```
- This replaces an existing Vue + Tauri project (github.com/angelheredia138/playback-controller).
  Use it as architectural inspiration — NOT as a copy target. We're improving, not porting.
- The old project stored tokens in localStorage and made Spotify API calls from both frontend (via Tauri invoke)
  and backend (Rust). In this new architecture, ALL Spotify calls go through the C# backend.
- The old project ran a local HTTP server inside Tauri for OAuth callback.
  In the new architecture, the React frontend handles the callback route and sends the code to the backend.
- Spotify's February 2026 API changes do NOT affect any endpoints we use (Player, Playlists, User Profile, Auth).
- Spotify OAuth scopes needed: user-read-playback-state, user-modify-playback-state,
  streaming, playlist-read-private, playlist-read-collaborative, user-read-currently-playing
- The backend will eventually run on a Raspberry Pi. Keep dependencies lightweight.
- For this first phase, "session management" can be simple (in-memory token store keyed by a session ID,
  returned to frontend as an httpOnly cookie or a simple bearer token). We're a single-user app —
  no need for a database or full Identity framework. Keep it lean.
```

**Reference Implementation (Old Project — Inspiration Only):**

```
Old repo: github.com/angelheredia138/playback-controller

Key files for reference:
- src-tauri/src/main.rs — Rust backend with OAuth exchange, token refresh, all Spotify API calls
- pages/index.vue — Login page with "Login with Spotify" button
- pages/callback.vue — OAuth callback handler (extracts code from URL, exchanges for tokens)
- pages/playback.vue — Main playback UI (will be a future feature, not this prompt)

Auth flow in old project:
1. Frontend calls Tauri command `get_spotify_auth_url` -> backend builds authorize URL
2. Frontend does `window.location.href = authUrl` (redirects to Spotify)
3. Spotify redirects to http://127.0.0.1:4242/callback?code=XXX
4. callback.vue extracts `code`, calls `exchange_spotify_token` Tauri command
5. Backend POSTs to accounts.spotify.com/api/token with code + client credentials
6. Backend returns access_token, refresh_token, expires_in
7. Frontend stores tokens in localStorage, redirects to /playback

What to IMPROVE:
- Don't store tokens in localStorage (use backend-managed sessions)
- Don't split Spotify API calls between frontend and backend (all go through backend)
- Add proper error handling (old project has minimal error UI)
- Add proper loading states
- Add token refresh that's transparent to the user (old project had manual refresh timer)
```

---

## Non-Negotiable Rules

### Architectural (Backend — C# .NET 8)

- **Clean Architecture layers:**
  - `SpotifyController.Api` — Controllers, middleware, Program.cs configuration, CORS setup
  - `SpotifyController.Core` — Interfaces, DTOs/models, service contracts, configuration option models
  - `SpotifyController.Infrastructure` — Service implementations, Spotify HTTP client, token management
- Controllers are thin — delegate to services immediately.
- Services depend on interfaces only (injected via DI). No concrete dependencies.
- HttpClient usage goes through `IHttpClientFactory` with named/typed clients — never `new HttpClient()`.
- Configuration flows through strongly-typed `IOptions<T>` — never raw `IConfiguration` string key lookups in services.
- All public members have XML doc comments.
- Consistent **PascalCase** for all C# members regardless of scope. No underscore prefixes (e.g., `SpotifyService` not `_spotifyService`).
- `async/await` for all I/O. No `.Result` or `.Wait()`.
- Services return typed DTOs, not raw `HttpResponseMessage` or `JsonElement`.
- Use `CancellationToken` on all async controller actions and service methods.

### Architectural (Frontend — React + TypeScript + Vite)

- **Folder structure to establish:**
  ```
  src/
    components/     — Reusable UI components (Button, LoadingSpinner, ErrorMessage, etc.)
    pages/          — Route-level pages (LoginPage, CallbackPage, future: PlaybackPage)
    services/       — API service modules (authService.ts, future: spotifyService.ts)
    models/         — TypeScript interfaces matching backend DTOs
    hooks/          — Custom React hooks (useAuth, future: usePlayback, usePolling)
    context/        — React Context providers (AuthContext)
    utils/          — Pure utility functions (formatTime, etc.)
    App.tsx         — Root component with routing
    main.tsx        — Entry point
  ```
- **No hardcoded data** — all dynamic data fetched from backend.
- TypeScript interfaces mirror backend DTOs (backend PascalCase -> frontend camelCase via JSON serializer config).
- API service functions are `async`, return typed promises, handle errors consistently.
- Functional components + hooks only. No class components.
- Auth state managed via `AuthContext` + `useReducer`.
- Tailwind CSS for styling — dark theme (black/gray-900 backgrounds, green-500 Spotify accent, white text).

### Data Flow

- Backend is single source of truth for tokens and Spotify state.
- Frontend never calls Spotify APIs directly — everything proxied through C# backend.
- Auth tokens stored server-side. Frontend receives only a session identifier.
- On app load, frontend calls a "session check" endpoint to determine if already authenticated.

### Quality Gates

- **Get explicit approval on architecture before implementing ANY code.**
- Build both projects after each major step — halt on errors.
- Ask when uncertain — never guess.
- Since this is the first feature, every decision sets precedent. Be intentional.

---

## Phase 1: Research & Architecture (REQUIRED — Stop for Approval)

Since this is a greenfield project, there's no existing codebase to scan. Instead:

1. **Confirm tooling and versions:**
   - .NET 8 SDK available?
   - Node.js / npm version?
   - Verify `dotnet new` and `npm create vite` work.

2. **Propose the complete project structure:**

```
## Proposed Architecture

**This is the foundational scaffold. All future features build on these patterns.**

### Solution Structure
```

new-spotify-controller/
├── backend/
│ ├── SpotifyController.sln
│ ├── src/
│ │ ├── SpotifyController.Api/ — ASP.NET Core Web API (entry point)
│ │ │ ├── Controllers/
│ │ │ │ └── AuthController.cs — POST /api/auth/login-url
│ │ │ │ POST /api/auth/callback
│ │ │ │ POST /api/auth/refresh (internal)
│ │ │ │ GET /api/auth/me
│ │ │ │ POST /api/auth/logout
│ │ │ ├── Middleware/
│ │ │ │ └── SpotifyAuthMiddleware.cs — Validates session on protected routes
│ │ │ ├── Program.cs — DI, CORS, middleware pipeline
│ │ │ ├── appsettings.json — Non-secret config
│ │ │ └── appsettings.Development.json — Local dev overrides
│ │ │
│ │ ├── SpotifyController.Core/ — Interfaces + DTOs (no dependencies)
│ │ │ ├── Interfaces/
│ │ │ │ ├── ISpotifyAuthService.cs
│ │ │ │ └── ISessionManager.cs
│ │ │ ├── Models/
│ │ │ │ ├── SpotifyTokenResponse.cs
│ │ │ │ ├── SpotifyUserProfile.cs
│ │ │ │ ├── AuthCallbackRequest.cs
│ │ │ │ ├── LoginUrlResponse.cs
│ │ │ │ └── SessionInfo.cs
│ │ │ └── Configuration/
│ │ │ └── SpotifyOptions.cs — ClientId, ClientSecret, RedirectUri, Scopes
│ │ │
│ │ └── SpotifyController.Infrastructure/ — Implementations
│ │ ├── Services/
│ │ │ └── SpotifyAuthService.cs — OAuth exchange, refresh, profile fetch
│ │ ├── Session/
│ │ │ └── InMemorySessionManager.cs — Single-user token store
│ │ └── DependencyInjection.cs — Extension method for registering infra services
│ │
│ └── .gitignore
│
├── frontend/
│ ├── src/
│ │ ├── components/
│ │ │ ├── LoadingSpinner.tsx
│ │ │ └── ErrorMessage.tsx
│ │ ├── pages/
│ │ │ ├── LoginPage.tsx
│ │ │ └── CallbackPage.tsx
│ │ ├── services/
│ │ │ └── authService.ts
│ │ ├── models/
│ │ │ └── auth.ts
│ │ ├── hooks/
│ │ │ └── useAuth.ts
│ │ ├── context/
│ │ │ └── AuthContext.tsx
│ │ ├── utils/
│ │ ├── App.tsx
│ │ └── main.tsx
│ ├── index.html
│ ├── tailwind.config.js
│ ├── tsconfig.json
│ ├── vite.config.ts
│ ├── package.json
│ └── .env.example — VITE_API_BASE_URL=http://localhost:5000
│
├── COPILOT_TEMPLATE.md
├── README.md
└── .gitignore

```

### Auth Flow (Detailed)
```

1. User opens app -> React loads -> AuthContext checks GET /api/auth/me
2. If no valid session -> show LoginPage with "Login with Spotify" button
3. User clicks login -> frontend calls GET /api/auth/login-url
4. Backend builds Spotify authorize URL (with PKCE or standard auth code flow) -> returns URL
5. Frontend does window.location.href = url (full redirect to Spotify)
6. Spotify authenticates user -> redirects to frontend /callback?code=XXX
7. CallbackPage extracts `code` from URL -> POSTs to /api/auth/callback { code }
8. Backend exchanges code at accounts.spotify.com/api/token -> receives tokens
9. Backend stores tokens in InMemorySessionManager, generates session ID
10. Backend returns session ID as httpOnly cookie (or Authorization header for simplicity)
11. Frontend receives success -> AuthContext updates -> redirect to main app (future: /playback)
12. All subsequent API calls include session identifier
13. Backend middleware validates session, attaches tokens to request context
14. Token refresh happens transparently in backend when access_token is near expiry

```

### Key Design Decisions
```

- [ ] Session strategy: httpOnly cookie vs. simple bearer token returned to frontend?
      (For single-user Pi app, bearer token in memory is simpler and sufficient)
- [ ] PKCE vs. standard Authorization Code flow?
      (Standard is fine for confidential client — backend holds client_secret)
- [ ] JSON property naming: camelCase in API responses (System.Text.Json default)?

```

**Pre-Flight Checklist:**
```

- [ ] DTO field names consistent across backend ↔ frontend
- [ ] Services depend on interfaces only
- [ ] HttpClient via IHttpClientFactory
- [ ] Config via IOptions<SpotifyOptions>
- [ ] No Spotify calls from frontend — all proxied through backend
- [ ] Auth tokens never sent to frontend (only session ID)
- [ ] Frontend .env only contains API base URL (no secrets)
- [ ] Patterns established here are clean enough to replicate for all future features

```

**⛔ STOP.** Present this architecture to the user. Wait for approval and answers to the design decisions before writing any code.

---

## Phase 2: Implementation (Iterative, Build-Verified)

**Execution order:**

### Step 1 — Backend solution scaffold
Create the .NET solution with three projects and project references. Establish the folder structure. Add a health check endpoint (`GET /api/health -> { status: "ok" }`). Verify it builds and runs.

```

✅ Step 1 complete
Created: [file list]
Build: dotnet build — [pass/fail]
Run: dotnet run — health check returns 200

```

### Step 2 — Frontend scaffold
Create Vite + React + TypeScript project. Install Tailwind CSS. Set up folder structure. Create a minimal App.tsx that fetches from the health check endpoint. Verify CORS works.

```

✅ Step 2 complete
Created: [file list]
Build: npm run build — [pass/fail]
Run: npm run dev — health check response displayed

```

### Step 3 — Configuration & Spotify options
Add `SpotifyOptions` config model in Core. Add `appsettings.json` / `appsettings.Development.json` sections. Add `.env.example` for frontend. Add `.gitignore` entries for secrets. Register `IOptions<SpotifyOptions>` in DI.

```

✅ Step 3 complete
Modified: [file list]
Build: [pass/fail]
Config loads correctly from appsettings

```

### Step 4 — Core interfaces and DTOs
Create `ISpotifyAuthService`, `ISessionManager`, and all auth-related DTOs in Core. No implementations yet — just contracts.

```

✅ Step 4 complete
Created: [file list]
Build: [pass/fail] (should pass — no implementations needed yet)

```

### Step 5 — Infrastructure implementations
Implement `SpotifyAuthService` (OAuth code exchange, token refresh, fetch profile) using `IHttpClientFactory`. Implement `InMemorySessionManager`. Register in DI via `DependencyInjection.cs` extension method. Write the actual HTTP calls to Spotify's token and profile endpoints.

```

✅ Step 5 complete
Created: [file list]
Build: [pass/fail]

```

### Step 6 — Auth controller
Create `AuthController` with endpoints:
- `GET /api/auth/login-url` — returns Spotify authorize URL
- `POST /api/auth/callback` — accepts { code }, exchanges for tokens, creates session, returns session token
- `GET /api/auth/me` — validates session, returns user profile from Spotify
- `POST /api/auth/logout` — invalidates session

Add session validation middleware or use a simple custom auth handler.

```

✅ Step 6 complete
Created: [file list]
Build: [pass/fail]
Manual test: /api/auth/login-url returns valid Spotify URL

```

### Step 7 — Frontend auth models + service
Create TypeScript interfaces matching backend DTOs. Create `authService.ts` with functions: `getLoginUrl()`, `handleCallback(code)`, `getMe()`, `logout()`. All calls go to the backend API.

```

✅ Step 7 complete
Created: [file list]
Build: npm run build — [pass/fail]

```

### Step 8 — AuthContext + useAuth hook
Create `AuthContext` with state: `{ isAuthenticated, user, isLoading, error }`. Create `useAuth` hook. On app mount, call `getMe()` to check for existing session. Provide `login()`, `logout()` actions.

```

✅ Step 8 complete
Created: [file list]
Build: [pass/fail]

```

### Step 9 — Login page + Callback page
Create `LoginPage` — dark themed, centered, "Login with Spotify" green button. On click: fetch login URL from backend, redirect.
Create `CallbackPage` — extracts `code` from URL params, calls backend callback endpoint, on success updates AuthContext and redirects to home. Shows loading spinner during exchange, error message on failure.

```

✅ Step 9 complete
Created: [file list]
Build: [pass/fail]
Manual test: Full login flow works end-to-end

```

### Step 10 — App routing + authenticated layout
Set up React Router. Route `/` -> LoginPage (if not authenticated) or future PlaybackPage placeholder. Route `/callback` -> CallbackPage. Add a simple authenticated shell that shows logged-in user's display name and a logout button (top-right corner, matching old project's layout).

```

✅ Step 10 complete
Created/Modified: [file list]
Build: [pass/fail]
Full flow: Login -> Spotify -> Callback -> Authenticated Home -> Logout -> Login

````

---

## Phase 3: Integration & Verification

Run through the complete flow manually:

- [ ] App loads -> LoginPage shown (no session)
- [ ] Click "Login with Spotify" -> redirected to Spotify
- [ ] Authorize on Spotify -> redirected back to /callback
- [ ] Callback exchanges code -> session created -> redirected to authenticated home
- [ ] Authenticated home shows user profile info (display name at minimum)
- [ ] Refresh the browser -> session persists (re-checked via GET /api/auth/me)
- [ ] Click logout -> session cleared -> back to LoginPage
- [ ] Access /api/auth/me without session -> 401
- [ ] Invalid/expired token scenario -> backend refreshes transparently OR returns appropriate error
- [ ] Both projects build with zero warnings
- [ ] No secrets in committed files (check .gitignore)
- [ ] README has setup instructions (clone, configure .env/appsettings, run both projects)

---

## C# Coding Standards (For This and All Future Features)

```csharp
// XML docs on all public members
/// <summary>
/// Exchanges an authorization code for Spotify access and refresh tokens.
/// </summary>
/// <param name="code">The authorization code from Spotify's OAuth redirect.</param>
/// <param name="cancellationToken">Cancellation token.</param>
/// <returns>The token response containing access and refresh tokens.</returns>
public async Task<SpotifyTokenResponse> ExchangeCodeAsync(string code, CancellationToken cancellationToken)

// PascalCase everything, no underscore prefixes
public class SpotifyAuthService : ISpotifyAuthService
{
    private readonly HttpClient HttpClient;
    private readonly IOptions<SpotifyOptions> Options;
    private readonly ILogger<SpotifyAuthService> Logger;

    public SpotifyAuthService(
        HttpClient httpClient,  // <- injected via typed client registration
        IOptions<SpotifyOptions> options,
        ILogger<SpotifyAuthService> logger)
    {
        HttpClient = httpClient;
        Options = options;
        Logger = logger;
    }
}

// Controllers return ActionResult<T>
[HttpGet("me")]
public async Task<ActionResult<SpotifyUserProfile>> GetCurrentUser(CancellationToken cancellationToken)
{
    // thin — delegate immediately
    var profile = await AuthService.GetCurrentUserAsync(sessionId, cancellationToken);
    return Ok(profile);
}
````

## React/TypeScript Coding Standards (For This and All Future Features)

```typescript
// Interfaces in models/ — match backend DTO shape (camelCase)
export interface SpotifyUserProfile {
  displayName: string;
  imageUrl: string | null;
}

// Services — async, typed, error-handled
export async function getMe(): Promise<SpotifyUserProfile> {
  const response = await fetch(`${API_BASE}/api/auth/me`, {
    credentials: "include",
  });
  if (!response.ok) throw new Error("Not authenticated");
  return response.json();
}

// Components — functional, typed props
interface LoginPageProps {
  onLogin: () => void;
}

export function LoginPage({ onLogin }: LoginPageProps) {
  // ...
}
```

## Success Criteria

This foundational feature is complete when:

- [ ] Clean Architecture solution builds with zero warnings
- [ ] React app builds with zero warnings
- [ ] Full OAuth login flow works end-to-end
- [ ] Session management works (persist across refresh, clear on logout)
- [ ] GET /api/auth/me returns real Spotify profile data when authenticated
- [ ] Unauthenticated requests return 401
- [ ] Token refresh is handled transparently by backend
- [ ] No secrets in source control
- [ ] README documents setup and run instructions
- [ ] Patterns are clean, consistent, and ready to replicate for playback control features
