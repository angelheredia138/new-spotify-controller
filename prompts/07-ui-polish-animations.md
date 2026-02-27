# Feature: UI Polish — Background Art, Animations, & Final Styling

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

> **This prompt is FRONTEND ONLY.** No backend changes. This is the final polish pass — visual enhancements, animations, and responsive refinements to match (and improve upon) the old project's aesthetic.

> **Prerequisites:** All previous prompts (01–06) must be complete. The app should be fully functional before this prompt.

**Feature Name:**

```
UI Polish — Animated Background Art, Track Transition Animations, Responsive Layout, & Final Theme
```

**Acceptance Criteria:**

```
Animated Background:
- [ ] Full-screen background image derived from the artist image (or album art as fallback)
- [ ] Background is heavily blurred and darkened (blur + black overlay at ~50% opacity)
- [ ] When the track changes, the background cross-fades to the new image
- [ ] Background transitions use a swipe animation:
      - Skip Next / auto-advance: swipe LEFT (new image enters from right)
      - Skip Previous: swipe RIGHT (new image enters from left)
- [ ] Transition duration: ~500ms with ease-out curve
- [ ] Background stays static when paused (no unnecessary animations)

Song Info Transitions:
- [ ] When track changes, song info (title, artist, artwork) updates with the background transition
- [ ] Album artwork has a subtle shadow-lg effect
- [ ] Track metadata is legible against the blurred/darkened background

Login Page Polish:
- [ ] Login page matches the dark theme (already done, verify)
- [ ] "Spotify Playback Controller" title + Spotify green login button
- [ ] Clean, centered layout

Responsive Design:
- [ ] Primary target: Raspberry Pi official 7" display (~800x480)
- [ ] Also works on standard desktop browser windows
- [ ] Controls don't overflow on small screens
- [ ] Text truncates gracefully (long song titles, artist names)
- [ ] Playlist dropdown doesn't overflow viewport

Final Theme Consistency:
- [ ] Color palette: bg-black, text-white, accent #1DB954, muted text-gray-300/400, borders gray-700
- [ ] Font: clean sans-serif (default Tailwind sans stack is fine)
- [ ] All interactive elements have hover states (scale-105, color transitions)
- [ ] Focus states for keyboard accessibility (ring-2 ring-green-500)
- [ ] Consistent spacing and alignment across all components
- [ ] No visual regressions from previous prompts

Performance:
- [ ] Background images preloaded before transition (no flash of placeholder)
- [ ] Transitions are CSS-only (no JS animation libraries needed)
- [ ] No layout shifts during transitions
- [ ] App renders correctly on first load (no flicker)
```

**Developer Notes:**

```
- The old project's animated background (playback.vue lines 0-28, 1028-1082):
  * Uses Vue's <transition> component with dynamic transition names
  * Two background divs: old image + new image, toggled via showNewBg flag
  * CSS transitions: translateX(100%) for left swipe, translateX(-100%) for right swipe
  * 500ms cubic-bezier(0.4, 0, 0.2, 1) timing
  * Background style: full-size image, center, cover, with blur and dark overlay

- In React, implement this with:
  * CSS transitions via className toggling (or React Transition Group if desired)
  * Two stacked <div> elements for old/new backgrounds
  * A state flag that triggers the swap
  * Pure CSS animations — no framer-motion or other heavy libraries
  * Consider using CSS `transition` on opacity and transform properties

- The old project's bgStyle function:
  backgroundImage: url(imageUrl), backgroundSize: cover, backgroundPosition: center,
  filter: blur(30px), transform: scale(1.1) — scale(1.1) prevents blur edge artifacts

- Direction state:
  * Set swipe direction BEFORE triggering the state change
  * "left" = next track (swipeDirection stored in state/ref)
  * "right" = previous track
  * Reset direction after transition completes

- Image preloading: create an Image() object, set its src, wait for onload before triggering transition.
  This prevents a flash of no-image during the crossfade.

- The background overlay is a separate div with bg-black opacity-50, positioned absolute over the background.
  This ensures text readability regardless of background image brightness.

- For the old project's custom font, we used a local font file. For this project,
  just use Tailwind's default font stack unless specified otherwise.
```

**Reference Implementation (Old Project Patterns):**

```
Background HTML (playback.vue lines 0-28):
- Outer: relative min-h-screen bg-black overflow-hidden
- Background container: absolute inset-0 z-0 overflow-hidden pointer-events-none
- Two background divs inside a <transition> — toggled via showNewBg boolean
- Dark overlay: absolute inset-0 z-10 bg-black opacity-50
- Content: relative z-20 (sits above overlay)

Background Style (bgStyle function):
{
  backgroundImage: `url(${imageUrl})`,
  backgroundSize: 'cover',
  backgroundPosition: 'center',
  filter: 'blur(30px)',
  transform: 'scale(1.1)',  // prevents white edges from blur
}

CSS Transitions (playback.vue lines 1028-1082):
.swipe-left-enter-from  { transform: translateX(100%);  opacity: 0; }
.swipe-left-enter-to    { transform: translateX(0%);    opacity: 1; }
.swipe-left-leave-from  { transform: translateX(0%);    opacity: 1; }
.swipe-left-leave-to    { transform: translateX(-100%); opacity: 0; }
.swipe-right-enter-from { transform: translateX(-100%); opacity: 0; }
.swipe-right-enter-to   { transform: translateX(0%);    opacity: 1; }
.swipe-right-leave-from { transform: translateX(0%);    opacity: 1; }
.swipe-right-leave-to   { transform: translateX(100%);  opacity: 0; }
Timing: transition 500ms cubic-bezier(0.4, 0, 0.2, 1)

Background trigger (animateBgSwipe function, lines 703-725):
- Stores the new background image URL
- Sets swipe direction
- Toggles showNewBg flag (false -> true via setTimeout 10ms to ensure CSS transition triggers)
- afterBgTransition callback resets direction to "none"
```

---

## Non-Negotiable Rules

### Frontend React + TypeScript

- **No heavy animation libraries.** Pure CSS transitions + React state for toggle. No framer-motion, react-spring, etc.
- Background state managed alongside playback state (or in a dedicated background ref — propose in Phase 1).
- All CSS transitions defined in `index.css` or a dedicated CSS module — not inline style objects for animations.
- Tailwind utility classes for layout and theming; custom CSS only for animations.
- Images preloaded before triggering transitions.
- Accessible: all interactive elements have focus indicators, no content obscured by background.

### Quality Gates

- **Get explicit approval on architecture before implementing.**
- Test on both a standard browser window AND a ~800x480 viewport (simulate Pi display).
- Verify transitions work in both directions (next and previous).
- Verify no layout shifts or content flashes during page load or transitions.
- Build after each step — halt on errors.

---

## Phase 1: Research & Architecture (REQUIRED — Stop for Approval)

1. **Read the current PlaybackPage layout** — understand the component tree and DOM structure.
2. **Read the current PlaybackContext** — understand where `currentTrack.artistImageUrl` lives.
3. **Decide on background state management** — does swipe direction + old/new background image belong in PlaybackContext or local PlaybackPage state?
4. **Propose architecture:**

```
## Proposed Architecture

**Reference Pattern:** Old project's playback.vue background system

**Frontend:**
- CSS (src/index.css — EXTEND):
  - .swipe-left-enter, .swipe-left-exit, .swipe-right-enter, .swipe-right-exit
  - Background layer styles (.bg-layer: absolute, inset-0, cover, blur, scale)

- Components (src/components/playback/):
  - AnimatedBackground.tsx — manages two background layers (old + new),
    handles transition triggering, image preloading.
    Props: imageUrl, swipeDirection, onTransitionEnd

- Hooks:
  - useBackgroundTransition.ts — (optional) manages old/new image state + direction.
    Or this logic can live directly in AnimatedBackground.

- Pages:
  - PlaybackPage.tsx — MODIFIED: wrap content in a position-relative container,
    add AnimatedBackground as the bottom z-layer, dark overlay above it.

- State:
  - The "swipeDirection" is ephemeral and UI-only — it should NOT go in PlaybackContext.
    Store it as local state in PlaybackPage or in the AnimatedBackground component.
  - When the track changes (detected by comparing track IDs), trigger the background transition.
  - Skip Next sets direction = "left", Skip Previous sets direction = "right".

**Z-Index Stack (PlaybackPage):**
z-0:  AnimatedBackground (blurred artist/album image)
z-10: Dark overlay (bg-black opacity-50)
z-20: Content (UserHeader, PlaylistSelector, NowPlaying, ProgressBar, Controls, Volume)

**Pre-Flight Checklist:**
- [ ] Pure CSS transitions — no animation libraries
- [ ] Image preloading before transition trigger
- [ ] Swipe direction is local state, not in PlaybackContext
- [ ] Background uses artistImageUrl -> albumImageUrl -> placeholder fallback chain
- [ ] Scale(1.1) applied to prevent blur edge artifacts
- [ ] 800x480 viewport tested
- [ ] Focus indicators on all interactive elements
```

**⛔ STOP.** Wait for approval before writing any code.

---

## Phase 2: Implementation (Iterative, Build-Verified)

### Step 1 — CSS transition definitions

Add background transition CSS rules to `src/index.css`. Define the swipe-left and swipe-right enter/exit keyframes or transition classes. Define the `.bg-layer` base style (absolute, cover, center, blur, scale).

```
✅ Step 1 complete
   Modified: src/index.css
   Build: [pass/fail]
```

### Step 2 — Image preload utility

Create `src/utils/preloadImage.ts`:

```typescript
export function preloadImage(url: string): Promise<void> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => resolve();
    img.onerror = reject;
    img.src = url;
  });
}
```

```
✅ Step 2 complete
   Created: src/utils/preloadImage.ts
   Build: [pass/fail]
```

### Step 3 — AnimatedBackground component

Create `src/components/playback/AnimatedBackground.tsx`:

- Two stacked div layers: `oldBackground` and `newBackground`
- When `imageUrl` prop changes:
  1. Preload the new image
  2. Set swipe direction
  3. Move current image to `oldBackground`
  4. Set new image to `newBackground`
  5. Toggle a state flag to trigger CSS transition
  6. On transition end, reset direction
- CSS classes applied dynamically based on direction and transition state
- Background div style: `backgroundImage: url(...)`, `backgroundSize: cover`, `backgroundPosition: center`, `filter: blur(30px)`, `transform: scale(1.1)`

```
✅ Step 3 complete
   Created: src/components/playback/AnimatedBackground.tsx
   Build: [pass/fail]
```

### Step 4 — Integrate background into PlaybackPage

Restructure `PlaybackPage.tsx`:

- Outer container: `relative min-h-screen w-full overflow-hidden bg-black`
- `<AnimatedBackground>` as first child (z-0)
- Dark overlay div: `absolute inset-0 z-10 bg-black opacity-50`
- Content wrapper: `relative z-20` containing all existing components
- Pass `artistImageUrl` (with album/placeholder fallback) to AnimatedBackground
- Wire up swipe direction: skip next -> "left", skip previous -> "right"

```
✅ Step 4 complete
   Modified: src/pages/PlaybackPage.tsx
   Build: [pass/fail]
   Manual test: background transitions on track change
```

### Step 5 — Swipe direction integration

Connect playback control actions to swipe direction:

- When `skipNext()` is called, set direction = "left" before the API call
- When `skipPrevious()` is called, set direction = "right"
- When track changes via polling (auto-advance), default to "left"
- Direction resets after transition completes

```
✅ Step 5 complete
   Modified: src/pages/PlaybackPage.tsx (or relevant component)
   Build: [pass/fail]
```

### Step 6 — Responsive refinements

Test and adjust layout for ~800x480 viewport:

- Ensure controls don't overflow or stack awkwardly
- Song title and artist name truncate with ellipsis on small screens
- Playlist dropdown fits within viewport
- Volume slider has adequate width
- Progress bar spans the full width with appropriate padding
- Apply `text-sm` or responsive font sizes where needed

```
✅ Step 6 complete
   Modified: [various component files]
   Build: [pass/fail]
   Tested at: 800x480 viewport
```

### Step 7 — Focus states & accessibility

Add keyboard focus indicators to all interactive elements:

- Buttons: `focus:outline-none focus:ring-2 focus:ring-green-500 focus:ring-offset-2 focus:ring-offset-black`
- Inputs (volume slider): appropriate focus ring
- Dropdown: focus ring
- Ensure tab order is logical: controls -> volume -> playlist
- Add `aria-label` to icon-only buttons (Play, Pause, Skip, etc.)

```
✅ Step 7 complete
   Modified: [various component files]
   Build: [pass/fail]
```

### Step 8 — Final consistency pass

Review all components for:

- Consistent color usage (green-500 accent, gray-300 text, gray-700 borders)
- Consistent hover/transition effects
- Consistent spacing (Tailwind spacing scale)
- No orphan styles or unused CSS
- Clean component structure (no oversized components)

```
✅ Step 8 complete
   Modified: [files if any]
   Build: [pass/fail]
   Visual review: consistent and polished
```

---

## Phase 3: Integration & Verification

### Background & Transitions

- [ ] Background shows artist image (blurred, darkened) on page load
- [ ] Skip Next -> background swipes left with new artist image
- [ ] Skip Previous -> background swipes right
- [ ] Auto-advance (song ends) -> background swipes left
- [ ] Playlist change -> background updates with new track's image
- [ ] No flash of placeholder during transitions (images preloaded)
- [ ] Background doesn't animate during pause (no unnecessary transitions)
- [ ] Scale(1.1) prevents white blur edges

### Responsive

- [ ] Layout works at 800x480 (Pi display simulation)
- [ ] Layout works at 1920x1080 (desktop)
- [ ] Long song titles truncate with "..."
- [ ] Long artist names truncate with "..."
- [ ] Playlist names truncate at 30 chars
- [ ] Controls don't overlap or overflow at small sizes

### Accessibility

- [ ] All buttons have visible focus indicators
- [ ] Tab order is logical
- [ ] Icon-only buttons have aria-labels
- [ ] Content is readable against darkened background

### Theme Consistency

- [ ] Black background, white text, green-500 accents throughout
- [ ] Hover effects on all buttons (scale, color transition)
- [ ] Consistent rounded corners, shadows, borders
- [ ] Login page matches the overall theme

### No Regressions

- [ ] All playback controls still work
- [ ] Progress bar still works (smooth fill, seeking)
- [ ] Volume control still works (slider, mute)
- [ ] Playlist switching still works
- [ ] Auth flow still works (login, callback, session, logout)
- [ ] Frontend builds with zero warnings

---

## Success Criteria

This final polish is complete when:

- [ ] App visually matches (and improves upon) the old project's aesthetic
- [ ] Background art transitions are smooth and directional
- [ ] App is responsive for both Pi display and desktop
- [ ] Accessibility basics are covered
- [ ] Theme is consistent across all pages and components
- [ ] All functionality from prompts 01–06 still works
- [ ] Frontend builds cleanly
- [ ] The app is ready for deployment to Raspberry Pi
