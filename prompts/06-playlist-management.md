# Feature: Playlist Management — Browse, Select, & Switch Playlists

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

> **This prompt is FRONTEND ONLY.** Backend playlist endpoints (GET /api/playlists, GET /api/playlists/{id}/image, PUT /api/playback/playlist) were built in prompt 03. This prompt builds the playlist UI.

> **Prerequisites:** Prompts 01, 03, 04, and 05 must be complete.

**Feature Name:**

```
Playlist Management — Dropdown Selector, Playlist Image, & Active Playlist Detection
```

**Acceptance Criteria:**

```
Playlist Dropdown:
- [ ] Dropdown/select menu displaying the user's Spotify playlists
- [ ] Each option shows the playlist name (truncated to 30 chars with "..." if longer)
- [ ] Selecting a playlist switches Spotify playback to that playlist
- [ ] Currently active playlist is auto-detected from playback state context URI
- [ ] If the currently playing playlist is not in the user's list, it's added as "Unknown Playlist"
- [ ] Dropdown positioned in the top-right area (below UserHeader, above the main content)

Playlist Image:
- [ ] Displays the cover image of the currently selected/active playlist
- [ ] Image updates when a different playlist is selected
- [ ] Placeholder image shown when no playlist is active or image fails to load
- [ ] Image styled: ~80px square, rounded corners, shadow, border

Playlist Switching:
- [ ] Selecting a new playlist calls PUT /api/playback/playlist with the playlist ID
- [ ] After switching, the app syncs playback state to pick up the new track
- [ ] Fast polling for state change: check at 100ms, 300ms, 600ms, 1000ms after switching
  (same pattern as old project — Spotify takes a moment to update)
- [ ] During switch, existing playback controls remain responsive

State Management:
- [ ] Playlists list fetched from backend on PlaybackPage mount
- [ ] PlaybackContext extended with: playlists[], selectedPlaylistId, playlistImageUrl
- [ ] spotifyService.ts extended with: getPlaylists(), getPlaylistImage(id), changePlaylist(id)
  (if not already present from prompt 04)

General:
- [ ] Playlists fetched from backend — no hardcoded playlist data
- [ ] Error handling: if playlist fetch fails, show empty dropdown with console warning
- [ ] Frontend builds with zero errors and warnings
- [ ] No regressions to playback controls, progress bar, volume, or auth
```

**Developer Notes:**

```
- The old project's playlist UX (playback.vue lines 30-85):
  * Top-right corner: playlist dropdown + playlist cover image below it
  * Dropdown styled as dark select element
  * Image ~80px with rounded corners and border

- The old project's playlist switching (playback.vue lines 549-600):
  * Calls change_playlist with the playlist ID
  * Immediately fetches the new playlist image
  * Then does fast successive state checks at 100ms, 300ms, 600ms, 1000ms intervals
  * This is because Spotify's server-side state updates are not instantaneous

- The old project detects the active playlist from playbackState.context.uri:
  If it starts with "spotify:playlist:", extract the ID after the second ":"
  Then auto-select that playlist in the dropdown

- In the new React version:
  * Playlist state goes into PlaybackContext (alongside track/playback data)
  * A PlaylistSelector component encapsulates the dropdown + image
  * spotifyService.ts adds the playlist API functions
  * The fast-polling after switching can be a temporary effect in the handler

- Consider whether playlists need their own context/hook or if extending
  PlaybackContext is sufficient. Since playlists are tightly coupled to playback
  (switching a playlist changes the playback), keeping them in PlaybackContext
  is probably cleaner. Propose your approach in Phase 1.
```

**Reference Implementation (Old Project Patterns):**

```
Old project playlist UI (playback.vue lines 30-85):
- Dropdown: <select> with v-model bound to selectedPlaylist
- Options: v-for over availablePlaylists with id/name
- Name truncated: playlist.name.length > 30 ? slice + "..." : full name
- Playlist image: <img :src="playlistImage"> — 80px, rounded, shadow, border

Old project playlist state detection (playback.vue lines 919-945):
- Reads playbackState.context.uri
- Extracts playlist ID from "spotify:playlist:{id}" format
- Sets selectedPlaylist to that ID
- Adds to list if not found (as "Unknown Playlist")
- Fetches playlist image

Old project playlist switching (playback.vue lines 549-600):
- Calls change_playlist Tauri command
- Pre-fetches the new playlist image
- Successive state checks at 100ms, 300ms, 600ms, 1000ms
- Each check calls get_playback_state to see if context changed

Current React project patterns to follow:
- PlaybackContext (from prompt 04/05) — extend with playlist state
- spotifyService (from prompt 04) — add playlist functions
- Component placement: src/components/playback/PlaylistSelector.tsx
```

---

## Non-Negotiable Rules

### Frontend React + TypeScript

- Extend existing PlaybackContext — don't create a separate PlaylistContext.
- New component in `src/components/playback/PlaylistSelector.tsx`.
- TypeScript interface for `PlaylistSummary` in `src/models/playback.ts` (extend existing file).
- All playlist data comes from backend — no hardcoded playlists.
- The playlist image URL comes from the backend endpoint, not extracted from the playlist list.
- Follow existing component patterns from NowPlaying, PlaybackControls.

### Quality Gates

- **Get explicit approval on architecture before implementing.**
- Build after each major step — halt on errors.
- Test playlist switching with actual Spotify playback.
- Verify active playlist auto-detection works when opening the app mid-playback.

---

## Phase 1: Research & Architecture (REQUIRED — Stop for Approval)

1. **Read current PlaybackContext, spotifyService, and PlaybackPage** — understand existing state shape.
2. **Read backend playlist endpoint response shapes** — ensure TypeScript models match.
3. **Propose architecture:**

```
## Proposed Architecture

**Reference Pattern:** Existing PlaybackContext + NowPlaying component pattern

**Frontend:**
- Models (src/models/playback.ts — EXTEND):
  - PlaylistSummary — { id, name, imageUrl }

- Services (src/services/spotifyService.ts — EXTEND):
  - getPlaylists() -> PlaylistSummary[]
  - getPlaylistImage(id) -> string (image URL)
  - changePlaylist(playlistId) -> void

- Context (src/context/PlaybackContext.tsx — EXTEND):
  - State: + playlists: PlaylistSummary[], selectedPlaylistId: string | null, playlistImageUrl: string
  - Actions: + SET_PLAYLISTS, SET_SELECTED_PLAYLIST, SET_PLAYLIST_IMAGE
  - syncPlaybackState extended to fetch playlists and detect active playlist from context URI

- Components (src/components/playback/):
  - PlaylistSelector.tsx — dropdown + cover image + switching logic

- Pages:
  - PlaybackPage.tsx — MODIFIED to include PlaylistSelector in top-right area

**Layout update:**
┌──────────────────────────────────────┐
│                    [Playlist ▼][User]│  <- PlaylistSelector + UserHeader
│                    [Playlist Image]  │
│                                      │
│  [Art] Song Title                    │  <- NowPlaying
│        Artist Name                   │
│                                      │
│  1:23 ━━━━━━━━━━━━━━━━━━━━ 3:45     │  <- ProgressBar
│     [⇄] [⏮] [⏯] [⏭] [↻]   🔊━━━  │  <- Controls + Volume
└──────────────────────────────────────┘

**Pre-Flight Checklist:**
- [ ] PlaylistSummary interface matches backend DTO
- [ ] Active playlist detected from playback state context.uri
- [ ] Fast-polling after playlist switch (100ms, 300ms, 600ms, 1000ms)
- [ ] Playlist image fetched from backend endpoint
- [ ] State managed in PlaybackContext (not separate context)
- [ ] No hardcoded playlist data
```

**⛔ STOP.** Wait for approval before writing any code.

---

## Phase 2: Implementation (Iterative, Build-Verified)

### Step 1 — Extend models

Add `PlaylistSummary` interface to `src/models/playback.ts`.

```
✅ Step 1 complete
   Modified: src/models/playback.ts
   Build: [pass/fail]
```

### Step 2 — Extend spotifyService

Add `getPlaylists()`, `getPlaylistImage(id)`, and `changePlaylist(playlistId)` to `spotifyService.ts`.

```
✅ Step 2 complete
   Modified: src/services/spotifyService.ts
   Build: [pass/fail]
```

### Step 3 — Extend PlaybackContext

Add playlist-related state fields and actions to the reducer. Extend `syncPlaybackState` to:

1. Fetch playlists from backend
2. Read `context.uri` from playback state to detect active playlist
3. Fetch playlist image for the active playlist
4. If active playlist not in the list, add it as "Unknown Playlist"

```
✅ Step 3 complete
   Modified: src/context/PlaybackContext.tsx
   Build: [pass/fail]
```

### Step 4 — PlaylistSelector component

Create `src/components/playback/PlaylistSelector.tsx`:

- Dropdown `<select>` with playlist options (name truncated at 30 chars)
- Currently active playlist pre-selected
- On change: call changePlaylist(id) -> start fast-polling for state change -> sync
- Below dropdown: playlist cover image (~80px, rounded, shadow, border)
- Placeholder image when no playlist is active
- Styled: dark background, black select, consistent with the theme

Fast-polling logic after switch:

```typescript
const timeouts = [100, 300, 600, 1000];
for (const timeout of timeouts) {
  await new Promise((r) => setTimeout(r, timeout));
  await syncPlaybackState();
  // Could optionally check if context changed and break early
}
```

```
✅ Step 4 complete
   Created: src/components/playback/PlaylistSelector.tsx
   Build: [pass/fail]
```

### Step 5 — Integrate into PlaybackPage

Add `PlaylistSelector` to `PlaybackPage.tsx` in the top-right area. Position it alongside (or near) the UserHeader. Verify layout on small viewport.

```
✅ Step 5 complete
   Modified: src/pages/PlaybackPage.tsx
   Build: [pass/fail]
   Manual test: playlist dropdown shows playlists, switching works
```

---

## Phase 3: Integration & Verification

- [ ] Playlist dropdown loads with user's playlists on page mount
- [ ] Currently playing playlist is auto-selected in dropdown
- [ ] Playlist cover image displays correctly for the active playlist
- [ ] Selecting a different playlist switches Spotify playback to that playlist
- [ ] After switching, now-playing info updates with the new track
- [ ] Playlist names longer than 30 chars are truncated with "..."
- [ ] If playing from a playlist not in the user's library, it appears as "Unknown Playlist"
- [ ] Playlist image uses placeholder when no playlist is active
- [ ] All existing features (controls, progress, volume, auth) still work
- [ ] Layout looks correct on small viewport (~800x480)
- [ ] Frontend builds with zero warnings

---

## Success Criteria

Feature is complete when:

- [ ] Playlist dropdown is functional and auto-detects active playlist
- [ ] Playlist switching works with fast-polling for state sync
- [ ] Playlist cover image updates correctly
- [ ] PlaybackContext cleanly manages playlist state alongside playback state
- [ ] Build passes cleanly
- [ ] Ready for prompt 07 (UI polish, animations, final styling)
