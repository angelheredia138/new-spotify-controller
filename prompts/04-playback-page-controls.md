# Feature: Playback Page — Now Playing Display + Core Controls

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

> **This prompt is FRONTEND-HEAVY.** The backend endpoints from prompt 03 must already be implemented. This prompt builds the main PlaybackPage and core playback controls.

> **Prerequisites:** Prompts 01 (scaffold + auth) and 03 (playback backend) must be complete.

**Feature Name:**

```
Playback Page — Now Playing Display + Core Playback Controls (Play/Pause, Skip, Previous, Shuffle, Restart)
```

**Acceptance Criteria:**

```
Page Layout & Now Playing:
- [ ] PlaybackPage renders at route "/" when authenticated (replaces current HomePage placeholder)
- [ ] Displays currently playing track: song title, artist name, album artwork (large, ~128px)
- [ ] Displays artist image (fetched via backend's currently-playing endpoint)
- [ ] Shows "No track playing" state when nothing is active on Spotify
- [ ] User profile image + display name shown in top-right corner (reuse data from AuthContext)
- [ ] Logout button accessible from PlaybackPage

Playback Controls:
- [ ] Play/Pause toggle button — displays Play icon when paused, Pause icon when playing
- [ ] Skip Next button
- [ ] Skip Previous button
- [ ] Shuffle toggle — visually indicates active (green) vs inactive (gray)
- [ ] Restart Song button (seeks to beginning of current track)
- [ ] All controls centered horizontally at the bottom of the viewport
- [ ] Optimistic UI updates: when user clicks play -> immediately show pause icon,
      then sync with Spotify after a brief delay (don't wait for API response to update UI)

State Management:
- [ ] PlaybackContext created with useReducer — manages: currentTrack, isPlaying, shuffleState, devices
- [ ] usePlayback hook exposes state + action functions (play, pause, skipNext, skipPrevious, toggleShuffle, restart)
- [ ] Initial state load on mount: fetch playback state + currently playing from backend
- [ ] After any control action, re-sync state with backend after ~100ms delay

API Integration:
- [ ] spotifyService.ts created with functions for all backend playback endpoints
- [ ] All API calls go through the backend (no direct Spotify calls from frontend)
- [ ] Error handling: surface errors via toast/notification or inline error message
- [ ] Loading state shown on initial page load

General:
- [ ] Dark theme: black/gray-900 background, white text, Spotify green (#1DB954) accents
- [ ] Responsive layout works on small screens (Raspberry Pi display ~800x480)
- [ ] Frontend builds with zero errors and zero warnings
- [ ] No regressions to login/auth flow
```

**Developer Notes:**

```
- The old project's playback.vue is ~1000 lines of monolithic Vue code.
  DO NOT replicate that pattern. Break it into clean, focused React components.
- The old project's playback controls are centered at the bottom with this layout:
  [Shuffle] [Previous] [Play/Pause] [Next] [Restart]
  Replicate this control arrangement.
- Song info is displayed bottom-left with album art on the left, song title + artist to the right of it.
- The old project used Heroicons (Vue). For React, use @heroicons/react or lucide-react.
- Optimistic updates are important for responsive feel on the Pi — the old project does this:
  click play -> immediately set isPlaying = true -> then setTimeout(() => updateUIState(), 100)
- The old project has both updateUIState() (full sync) and fastStateSync() (minimal sync).
  In the new React version, prefer a single sync function with an optional "force full refresh" parameter.
- The PlaybackContext should follow the exact same useReducer pattern as AuthContext.
- spotifyService.ts should follow the exact same pattern as authService.ts.
- The current HomePage.tsx should be REPLACED by PlaybackPage.tsx — update routing in App.tsx.
```

**Reference Implementation (Existing Features to Mirror):**

```
Frontend Auth Pattern (established in prompt 01):
- Context:   frontend/src/context/AuthContext.tsx (useReducer pattern)
- Hook:      frontend/src/hooks/useAuth.ts
- Service:   frontend/src/services/authService.ts (async functions calling backend)
- Models:    frontend/src/models/auth.ts (TypeScript interfaces)
- Page:      frontend/src/pages/LoginPage.tsx

Old Project Layout Reference (playback.vue):
- Lines 87-115:  Song info section (album art + title + artist)
- Lines 115-175: Playback controls (shuffle, prev, play/pause, next, restart)
- Lines 205-240: Script imports + state setup
- Lines 608-710: Control action functions (togglePlayPause, nextTrack, previousTrack, etc.)
- Lines 945-983: onMounted lifecycle (initial state load)
```

---

## Non-Negotiable Rules

### Architectural (Frontend — React + TypeScript)

- **Folder structure:**
  - `src/components/` — Reusable UI components
  - `src/components/playback/` — Playback-specific components (NowPlaying, PlaybackControls, etc.)
  - `src/pages/` — Route-level page components (PlaybackPage replaces HomePage)
  - `src/services/` — API service modules (spotifyService.ts alongside authService.ts)
  - `src/models/` — TypeScript interfaces matching backend DTOs
  - `src/hooks/` — Custom React hooks (usePlayback)
  - `src/context/` — React Context providers (PlaybackContext alongside AuthContext)
- **No hardcoded data** — all track info, playback state comes from backend.
- TypeScript interfaces mirror backend DTOs (camelCase in frontend).
- API service functions are `async`, return typed promises, handle errors consistently.
- Functional components + hooks only. No class components.
- State management via `PlaybackContext` + `useReducer`.
- Tailwind CSS for styling.

### Component Decomposition

The PlaybackPage must be composed of focused, single-responsibility components:

```
PlaybackPage
├── UserHeader          — top-right: user avatar, display name, logout button
├── NowPlaying          — song artwork, title, artist, artist image
├── PlaybackControls    — shuffle, prev, play/pause, next, restart buttons
└── (future: ProgressBar, VolumeControl, PlaylistSelector — NOT in this prompt)
```

### Quality Gates

- **Get explicit approval on architecture before implementing.**
- Build after each major step — halt on errors.
- Ask when uncertain — never guess.
- Follow the AuthContext/authService patterns EXACTLY for PlaybackContext/spotifyService.

---

## Phase 1: Research & Architecture (REQUIRED — Stop for Approval)

1. **Read the existing frontend code** — `AuthContext.tsx`, `useAuth.ts`, `authService.ts`, `auth.ts` models, `LoginPage.tsx`, `App.tsx`. Map the exact patterns.
2. **Read the backend playback endpoints** (from prompt 03) — note exact response shapes for frontend model definitions.
3. **Propose architecture:**

```
## Proposed Architecture

**Reference Pattern:** AuthContext + authService + LoginPage

**Frontend:**
- Models (src/models/):
  - playback.ts — CurrentTrack, PlaybackState, Device, ShuffleToggleResult interfaces

- API Service (src/services/):
  - spotifyService.ts — getPlaybackState(), getCurrentlyPlaying(), play(), pause(),
                          skipNext(), skipPrevious(), toggleShuffle(), restart()

- Context (src/context/):
  - PlaybackContext.tsx — useReducer with state: { currentTrack, isPlaying, shuffleState,
                           isLoading, error }. Actions: SET_TRACK, SET_PLAYING, SET_SHUFFLE,
                           SET_LOADING, SET_ERROR, SYNC_STATE

- Hooks (src/hooks/):
  - usePlayback.ts — re-exports from PlaybackContext

- Components (src/components/playback/):
  - NowPlaying.tsx      — displays album art, song title, artist name
  - PlaybackControls.tsx — the 5 control buttons with click handlers
  - UserHeader.tsx       — user profile image, name, logout (top-right)

- Pages (src/pages/):
  - PlaybackPage.tsx — composes UserHeader + NowPlaying + PlaybackControls
  - (HomePage.tsx removed or replaced)

- Routing (App.tsx):
  - "/" -> PlaybackPage (protected)
  - Remove or redirect from HomePage

**Pre-Flight Checklist:**
- [ ] TypeScript interfaces match backend DTO shapes exactly
- [ ] spotifyService follows authService pattern (fetch + error handling)
- [ ] PlaybackContext follows AuthContext pattern (useReducer + provider)
- [ ] No Spotify calls from frontend — all via spotifyService -> backend
- [ ] Optimistic updates on control actions
- [ ] Components are small and focused (not a monolith)
- [ ] Existing auth flow not broken
```

**⛔ STOP.** Wait for approval before writing any code.

---

## Phase 2: Implementation (Iterative, Build-Verified)

### Step 1 — Frontend TypeScript models

Create `src/models/playback.ts` with interfaces matching the backend DTOs from prompt 03:
`CurrentTrack`, `PlaybackState`, `Device`, `ShuffleToggleResult`

```
✅ Step 1 complete
   Created: src/models/playback.ts
   Build: npm run build — [pass/fail]
```

### Step 2 — Spotify API service

Create `src/services/spotifyService.ts` following `authService.ts` pattern exactly. Implement all playback control + state functions. All use `fetch()` with `credentials: 'include'` for session cookie.

```
✅ Step 2 complete
   Created: src/services/spotifyService.ts
   Build: [pass/fail]
```

### Step 3 — PlaybackContext + usePlayback

Create `src/context/PlaybackContext.tsx` using `useReducer` (mirror AuthContext exactly). State includes: `currentTrack`, `isPlaying`, `shuffleState`, `isLoading`, `error`. Expose `syncPlaybackState()`, `play()`, `pause()`, `skipNext()`, `skipPrevious()`, `toggleShuffle()`, `restart()`.

Create `src/hooks/usePlayback.ts` as the clean re-export.

Implement optimistic updates:

- `play()` -> immediately dispatch `SET_PLAYING(true)` -> call API -> schedule `syncPlaybackState` after 100ms
- Same pattern for pause, shuffle toggle, etc.

```
✅ Step 3 complete
   Created: src/context/PlaybackContext.tsx, src/hooks/usePlayback.ts
   Build: [pass/fail]
```

### Step 4 — NowPlaying component

Create `src/components/playback/NowPlaying.tsx`:

- Receives `currentTrack` from usePlayback (or as props — your call, propose in Phase 1)
- Displays album art (128px square, rounded corners, shadow)
- Song title in white, bold, larger font
- Artist name in gray-300, smaller font
- When no track: show placeholder image + "No track playing" text
- Layout: art on left, text to the right, vertically centered, positioned bottom-left of page

```
✅ Step 4 complete
   Created: src/components/playback/NowPlaying.tsx
   Build: [pass/fail]
```

### Step 5 — PlaybackControls component

Create `src/components/playback/PlaybackControls.tsx`:

- Five buttons in a row: Shuffle | Previous | Play/Pause | Next | Restart
- Play/Pause is larger (p-4 rounded-full bg-white text-black) — rest are p-2 text-gray-300
- Shuffle button: green-500 when active, gray-300 when inactive
- Hover effects: scale-105 transition-transform
- Each button calls the corresponding usePlayback action
- Uses heroicons or lucide-react for icons

```
✅ Step 5 complete
   Created: src/components/playback/PlaybackControls.tsx
   Build: [pass/fail]
```

### Step 6 — UserHeader component

Create `src/components/playback/UserHeader.tsx`:

- Positioned top-right (absolute)
- User profile image (small, rounded-full) + display name
- Logout button
- Uses useAuth for user data and logout action

```
✅ Step 6 complete
   Created: src/components/playback/UserHeader.tsx
   Build: [pass/fail]
```

### Step 7 — PlaybackPage + routing

Create `src/pages/PlaybackPage.tsx`:

- Full-screen dark background (min-h-screen bg-black)
- Composes: UserHeader (top-right) + NowPlaying (bottom-left area) + PlaybackControls (bottom-center)
- On mount: call `syncPlaybackState()` to load initial state
- Show LoadingSpinner during initial load

Update `App.tsx`:

- Replace HomePage with PlaybackPage at protected `/` route
- Remove HomePage.tsx (or keep as a redirect)

Wrap app with `PlaybackProvider` in the provider tree (inside AuthProvider, since playback needs auth).

```
✅ Step 7 complete
   Created: src/pages/PlaybackPage.tsx
   Modified: src/App.tsx
   Build: [pass/fail]
   Manual test: Login -> PlaybackPage with real Spotify data
```

---

## Phase 3: Integration & Verification

- [ ] Login -> redirected to PlaybackPage (not old HomePage)
- [ ] PlaybackPage shows currently playing track from Spotify
- [ ] Album artwork displays correctly
- [ ] Song title and artist name display correctly
- [ ] Play/Pause button toggles correctly with icon change
- [ ] Skip Next advances to next track, UI updates
- [ ] Skip Previous goes back, UI updates
- [ ] Shuffle toggle changes color (green ↔ gray) and state
- [ ] Restart Song seeks to beginning
- [ ] "No track playing" state shows when nothing is active
- [ ] User profile image and name shown in top-right
- [ ] Logout works from PlaybackPage
- [ ] Optimistic updates feel responsive (no delay on button press)
- [ ] Frontend builds with zero warnings
- [ ] Auth flow still works end-to-end (login, callback, session persistence)
- [ ] Page works on small viewport (~800x480 for Pi display)

---

## Success Criteria

Feature is complete when:

- [ ] PlaybackPage is the authenticated home page
- [ ] Now playing info is accurate and updates after control actions
- [ ] All 5 control buttons work correctly with optimistic updates
- [ ] User profile + logout accessible from PlaybackPage
- [ ] Components are well-decomposed (not a monolith)
- [ ] Pattern matches AuthContext/authService conventions
- [ ] Both frontend and backend build cleanly
- [ ] Ready for prompt 05 (progress bar, volume, polling) to extend PlaybackPage
