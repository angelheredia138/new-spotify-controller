# Feature: Progress Bar, Volume Control, & Real-Time Polling

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

> **This prompt is FRONTEND ONLY.** All backend endpoints needed (seek, volume, playback state) were built in prompt 03. This prompt adds the progress bar, volume slider, and real-time polling to the PlaybackPage from prompt 04.

> **Prerequisites:** Prompts 01, 03, and 04 must be complete.

**Feature Name:**

```
Progress Bar, Volume Control, & Real-Time State Polling
```

**Acceptance Criteria:**

```
Progress Bar:
- [ ] Horizontal progress bar displayed between Now Playing info and Playback Controls
- [ ] Shows current position and total duration in mm:ss format (e.g., "1:23 / 3:45")
- [ ] Progress bar fills smoothly via a LOCAL timer (no API polling for progress animation)
- [ ] Local timer increments progressMs every ~50ms using performance.now() for accuracy
- [ ] When track ends (progressMs >= durationMs), local timer stops, progress pegs to max
- [ ] Progress bar is clickable/draggable — seeking to a position calls PUT /api/playback/seek
- [ ] After seeking, progress bar immediately jumps to the new position (optimistic update)
- [ ] Progress bar styled: green-500 fill, gray-600 background track, rounded

Volume Control:
- [ ] Volume slider positioned at bottom-right of the viewport
- [ ] Range input (0–100) with Spotify green gradient fill
- [ ] Mute/unmute toggle button next to the slider (speaker icon)
- [ ] Mute -> stores previous volume, sets to 0. Unmute -> restores previous volume
- [ ] Volume changes are DEBOUNCED — only send API call after 300ms of no slider movement
- [ ] Slider appearance updates immediately (optimistic) even while debouncing API call
- [ ] If API call fails, rollback slider to last known working value
- [ ] SpeakerXMark icon when muted (volume = 0), SpeakerWave icon otherwise

Real-Time Polling:
- [ ] Every 3 seconds, sync progress with Spotify (correct for drift between local timer and actual position)
- [ ] On full sync: also update isPlaying, shuffleState, currentTrack (detect song changes)
- [ ] When song changes during polling, update NowPlaying display with new track info
- [ ] When track naturally ends, trigger a full state sync to load the next track
- [ ] Polling pauses when playback is paused (no unnecessary API calls)
- [ ] Polling and local timer clean up properly on unmount (no memory leaks)
- [ ] Polling and local timer restart correctly after play/pause toggle

Integration:
- [ ] ProgressBar and VolumeControl are new components added to PlaybackPage layout
- [ ] PlaybackContext extended with: progressMs, durationMs, volumePercent state
- [ ] spotifyService.ts extended with: seek(positionMs), setVolume(volumePercent)
      (if not already added in prompt 04)
- [ ] Frontend builds with zero errors and zero warnings
- [ ] No regressions to existing controls or auth flow
```

**Developer Notes:**

```
- The old project's local timer pattern (from playback.vue lines 847-888) is critical for smooth UX:
  * A setInterval at 50ms uses performance.now() delta to increment progressMs
  * This avoids janky progress that would result from polling the API every 50ms
  * A SEPARATE setInterval at 3000ms calls syncWithSpotify() to correct drift
  * Both intervals are stored and cleaned up on unmount

- The old project's volume debounce pattern (lines 717-746):
  * On slider input, update visual immediately
  * Set a 300ms timeout — if slider moves again within 300ms, reset the timeout
  * Only call the API when the timeout fires
  * On API error, rollback to lastVolumeValue

- The old project's mute toggle (lines 776-794):
  * Stores previousVolume before muting
  * Toggle: if volume is 0, restore; else save and set to 0

- In the new React version, implement these as custom hooks:
  * useProgressTimer — manages local timer + periodic sync
  * useVolumeControl — manages slider state + debounce + mute

- The progress bar should be a CONTROLLED component driven by PlaybackContext state.
  The local timer dispatches to the context. The sync interval also dispatches to the context.
  This avoids competing state.

- formatTime utility: Math.floor(ms / 1000) -> minutes:seconds with zero-padded seconds
  Put this in src/utils/formatTime.ts

- Volume slider CSS: use an inline background gradient for the fill effect:
  linear-gradient(to right, #1DB954 0%, #1DB954 ${volume}%, #4B5563 ${volume}%, #4B5563 100%)
```

**Reference Implementation (Old Project Patterns):**

```
Old project local timer (playback.vue):
- startLocalTimer() — lines 863-888:
  * setInterval every 50ms using performance.now() for elapsed calculation
  * Stops when progressMs >= durationMs
  * Separate syncInterval every 3s calls syncWithSpotify()

- stopLocalTimer() — lines 851-862:
  * Clears both localTimer and syncInterval

- syncWithSpotify() — lines 798-805:
  * Calls fetch_current_song, updates progressMs only (minimal sync)

- debouncedUpdateVolume() — lines 730-748:
  * clearTimeout + setTimeout(300ms) pattern
  * Calls updateVolume() which sends API request

- toggleMute() — lines 776-794:
  * Uses previousVolume ref to store/restore

- formatTime() — lines 892-897:
  * Simple ms -> "m:ss" formatter

Current React project patterns to follow:
- PlaybackContext (from prompt 04) — extend, don't replace
- spotifyService.ts (from prompt 04) — add seek/volume functions
- Component structure (from prompt 04) — add ProgressBar + VolumeControl to PlaybackPage
```

---

## Non-Negotiable Rules

### Frontend React + TypeScript

- Extend existing PlaybackContext — don't create a separate context for progress/volume.
- New components go in `src/components/playback/` alongside NowPlaying and PlaybackControls.
- Custom hooks in `src/hooks/` — `useProgressTimer.ts`, `useVolumeControl.ts`.
- Utility functions in `src/utils/`.
- All timers/intervals MUST be cleaned up on unmount via `useEffect` cleanup functions.
- Debounce implemented with `useRef` for timeout IDs — not external debounce libraries.
- The local timer uses `useRef` for the interval ID and `performance.now()` for accuracy.
- Volume slider needs both `onChange` (for React state) and visual feedback on every frame.

### Quality Gates

- **Get explicit approval on architecture before implementing.**
- Build after each major step — halt on errors.
- Verify timer cleanup by checking for console warnings about state updates on unmounted components.
- Test with Spotify playing and paused — both states must behave correctly.

---

## Phase 1: Research & Architecture (REQUIRED — Stop for Approval)

1. **Read the current PlaybackContext, PlaybackPage, and spotifyService** to understand existing state shape and patterns.
2. **Plan the state extensions** — what new fields go into PlaybackContext? What new dispatches?
3. **Propose architecture:**

```
## Proposed Architecture

**Reference Pattern:** Existing PlaybackContext + old project timer/volume logic

**Frontend:**
- Utils (src/utils/):
  - formatTime.ts — ms -> "m:ss" formatter

- Hooks (src/hooks/):
  - useProgressTimer.ts — manages local 50ms timer + 3s sync interval.
    Dispatches PROGRESS_TICK and SYNC_STATE to PlaybackContext.
    Starts on play, stops on pause, cleans up on unmount.
  - useVolumeControl.ts — manages volume state, debounced API calls, mute/unmute.
    Returns { volume, isMuted, onVolumeChange, onMuteToggle }.

- Context (src/context/):
  - PlaybackContext.tsx — EXTENDED with:
    * State: progressMs, durationMs, volumePercent
    * Actions: SET_PROGRESS, SET_DURATION, SET_VOLUME, PROGRESS_TICK, SYNC_STATE

- Services (src/services/):
  - spotifyService.ts — ADD: seek(positionMs), setVolume(volumePercent)
    (if not already present from prompt 04)

- Components (src/components/playback/):
  - ProgressBar.tsx — clickable/draggable bar + time labels
  - VolumeControl.tsx — slider + mute button

- Pages:
  - PlaybackPage.tsx — MODIFIED: add ProgressBar between NowPlaying and Controls,
    add VolumeControl at bottom-right

**Layout (PlaybackPage final):**
┌──────────────────────────────────────┐
│                        [User] [Logout]│  <- UserHeader (top-right)
│                                       │
│                                       │
│  [Art] Song Title                     │  <- NowPlaying (bottom-left area)
│        Artist Name                    │
│                                       │
│  1:23 ━━━━━━━━━━━━━━━━━━━━━━ 3:45    │  <- ProgressBar
│     [⇄] [⏮] [⏯] [⏭] [↻]    🔊━━━  │  <- Controls (center) + Volume (right)
└──────────────────────────────────────┘

**Pre-Flight Checklist:**
- [ ] Timers cleaned up on unmount
- [ ] Debounce uses useRef, not external lib
- [ ] Local timer uses performance.now() for accuracy
- [ ] PlaybackContext extended, not replaced
- [ ] Volume rollback on API error
- [ ] Polling pauses when playback paused
```

**⛔ STOP.** Wait for approval before writing any code.

---

## Phase 2: Implementation (Iterative, Build-Verified)

### Step 1 — formatTime utility

Create `src/utils/formatTime.ts`. Simple function: takes ms (number), returns "m:ss" string.

```
✅ Step 1 complete
   Created: src/utils/formatTime.ts
   Build: [pass/fail]
```

### Step 2 — Extend spotifyService

Add `seek(positionMs: number)` and `setVolume(volumePercent: number)` to `spotifyService.ts` if not already present.

```
✅ Step 2 complete
   Modified: src/services/spotifyService.ts
   Build: [pass/fail]
```

### Step 3 — Extend PlaybackContext state

Add `progressMs`, `durationMs`, `volumePercent` to the context state and reducer. Add corresponding action types: `SET_PROGRESS`, `SET_DURATION`, `SET_VOLUME`, `PROGRESS_TICK`. Ensure `syncPlaybackState` now also fetches and dispatches progress, duration, and volume data.

```
✅ Step 3 complete
   Modified: src/context/PlaybackContext.tsx
   Build: [pass/fail]
```

### Step 4 — useProgressTimer hook

Create `src/hooks/useProgressTimer.ts`:

- Accepts: `isPlaying`, `progressMs`, `durationMs`, and a `dispatch` function (or a `syncPlaybackState` callback)
- When `isPlaying` is true:
  - Starts a 50ms interval that calculates elapsed time via `performance.now()` and dispatches `PROGRESS_TICK`
  - Starts a 3s interval that calls `syncPlaybackState()` (or a lighter sync function)
- When `isPlaying` becomes false: stops both intervals
- When track ends: stops local timer, optionally triggers full sync
- Cleanup on unmount: clears all intervals
- Returns nothing (side-effect only hook) — or returns `{ resetTimer }` if needed after seek

```
✅ Step 4 complete
   Created: src/hooks/useProgressTimer.ts
   Build: [pass/fail]
```

### Step 5 — useVolumeControl hook

Create `src/hooks/useVolumeControl.ts`:

- Internal state: `volume` (number), `previousVolume` (number), `isMuted` (derived: volume === 0)
- `onVolumeChange(newVolume)`: update local state immediately, set 300ms debounce timeout for API call
- `onMuteToggle()`: if muted -> restore previousVolume; if not -> save current, set to 0. Call API.
- On API error: rollback to last successful value
- Debounce timeout stored in `useRef`, cleared on unmount
- Syncs initial volume from PlaybackContext on mount and when context volume changes

```
✅ Step 5 complete
   Created: src/hooks/useVolumeControl.ts
   Build: [pass/fail]
```

### Step 6 — ProgressBar component

Create `src/components/playback/ProgressBar.tsx`:

- Displays: `formatTime(progressMs)` | progress bar | `formatTime(durationMs)`
- Progress bar is a div with percentage-width inner div (green fill)
- Click handler: calculate clicked position as percentage -> convert to ms -> call seek -> optimistic update
- Optional: drag support using mouse/touch events (can be simpleified to click-only for v1)
- Styled: h-1 or h-2, rounded, bg-gray-600 track, bg-green-500 fill

```
✅ Step 6 complete
   Created: src/components/playback/ProgressBar.tsx
   Build: [pass/fail]
```

### Step 7 — VolumeControl component

Create `src/components/playback/VolumeControl.tsx`:

- Range input (0–100) with inline gradient background style
- Mute/unmute button with SpeakerWave/SpeakerXMark icons
- Uses the `useVolumeControl` hook for all logic
- Right-aligned layout: [icon] [slider]

```
✅ Step 7 complete
   Created: src/components/playback/VolumeControl.tsx
   Build: [pass/fail]
```

### Step 8 — Integrate into PlaybackPage

Add `ProgressBar` and `VolumeControl` to `PlaybackPage.tsx`. Wire up `useProgressTimer` hook in the page (or in PlaybackContext provider). Verify the full layout matches the proposed diagram.

```
✅ Step 8 complete
   Modified: src/pages/PlaybackPage.tsx
   Build: [pass/fail]
   Manual test: progress bar fills, volume slider works, mute toggles
```

---

## Phase 3: Integration & Verification

- [ ] Progress bar advances smoothly while playing (visually smooth, no jumps)
- [ ] Progress bar stops when paused
- [ ] Progress bar corrects drift every 3 seconds (doesn't accumulate error)
- [ ] Time labels update correctly: "0:00 / 3:45" -> "1:23 / 3:45" -> "3:45 / 3:45"
- [ ] Clicking on progress bar seeks to that position
- [ ] After seeking, progress bar jumps immediately then continues from new position
- [ ] Volume slider changes volume on Spotify
- [ ] Volume slider visual updates instantly (no 300ms lag on the UI)
- [ ] Mute -> volume goes to 0, speaker icon changes. Unmute -> restores previous volume
- [ ] Volume API error -> slider rolls back to last working value
- [ ] When song ends naturally, next song loads with updated info
- [ ] Polling stops when paused, resumes when playing
- [ ] No console warnings about state updates on unmounted components
- [ ] All existing features (controls, now playing, auth) still work
- [ ] Frontend builds with zero warnings

---

## Success Criteria

Feature is complete when:

- [ ] Smooth, accurate progress bar with local timer
- [ ] Debounced volume control with mute/unmute
- [ ] Background polling keeps state in sync without excessive API calls
- [ ] All timers and intervals properly cleaned up
- [ ] Layout matches proposed diagram
- [ ] Build passes cleanly
- [ ] Ready for prompt 06 (playlist management) to add the final major feature
