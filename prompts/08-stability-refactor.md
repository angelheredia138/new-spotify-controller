# Stability Refactor — Session Durability, Playback Polling, and Error Handling

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

This prompt is derived from a full codebase audit (`docs/AUDIT.md`). Read that document first — it contains the root-cause analysis behind every work item below, with file and line references.

---

## Context

The app is deployed on a Raspberry Pi as an always-on kiosk: systemd starts the backend on boot, and a Chromium autostart entry opens the SPA fullscreen. Two bugs are reproducible in daily use:

1. **When a song finishes, the UI freezes at the end of the track and never advances.** Spotify keeps playing on the PC; the Pi's display is stuck until a button is pressed or the page is refreshed.
2. **Intermittent, unexplained logouts.** Sometimes after about an hour, always after a reboot, and occasionally after a brief network blip.

Both have been traced to specific, independent defects. This is not an exploratory debugging task — the causes are known and documented. The work is to fix them correctly and to remove the structural conditions that let them happen (duplicated error handling, over-broad `catch` blocks, timer-driven control flow).

---

## Hard Constraints

### The UI does not change

This is the single most important constraint. The visual design is finished and must be preserved exactly.

- **Do not modify `frontend/src/index.css`.** The `.bg-layer` / `.swipe-*` animation system is correct.
- **Do not change any Tailwind class string** in any component, unless a class is being applied to a newly extracted element that renders identically.
- **Do not change the component tree, layout, spacing, colors, icons, or copy** of `NowPlaying`, `PlaybackControls`, `ProgressBar`, `VolumeControl`, `PlaylistSelector`, `UserHeader`, `AnimatedBackground`, `LoginPage`, `LoadingSpinner`, or `ErrorMessage`.
- **Do not touch the `AnimatedBackground` phase machine.** The `preparing` → double-`requestAnimationFrame` → `animating` sequence is deliberate and correct.
- Component **props** may change shape where the state layer beneath them changes. Rendered output must not.

A screenshot of the running app before and after this refactor should be indistinguishable.

### Architecture

Follow the rules in `prompts/COPILOT_TEMPLATE.md` — Clean Architecture layering, thin controllers, interface-only dependencies, typed `HttpClient`, `IOptions<T>`, XML docs on public members, PascalCase C# members with no underscore prefix, `async`/`await` for all I/O.

Note that `InMemorySessionManager` currently declares `_cleanupTimer`, which violates the project's own naming rule. Bring it in line rather than propagating the exception.

### Verification

- `dotnet build` and `npm run build` pass with zero warnings after each phase.
- No behaviour outside the listed scope changes.
- After Phases 1 and 2, do a manual end-to-end pass on the Pi, not just on the dev machine.

---

# Phase 1 — Playback: make the poller unkillable (P0)

## 1.1 — Track end permanently stops all polling

**Priority:** P0 · **Files:** `frontend/src/hooks/useProgressTimer.ts`, `frontend/src/context/PlaybackContext.tsx`

**Summary:** When a track finishes, the playback UI freezes on the last frame and never advances to the next song.

**Root cause:** `stopTimers()` clears both the 50 ms progress tick *and* the 3 s sync interval. The track-end branch inside the tick calls `stopTimers()` and fires a single `syncPlaybackState()`. The only thing that can restart either timer is the effect at line 88, whose deps are `[isPlaying, durationMs]`.

That one sync fires at the exact moment Spotify's `/me/player` is least reliable. In the common case it still reports the old track — `isPlaying` stays `true`, `durationMs` is unchanged, the effect deps do not change, and the timers are never restarted. If instead it returns `204`, `isPlaying` flips to `false` and `stopTimers()` runs again. Every path ends with zero polling and no way back.

**Reproduction:**

1. Start playback on the PC from a playlist with more than one track.
2. Open the app on the Pi (or at `http://127.0.0.1:5173`).
3. Let the current track play to completion without touching any control.
4. **Expected:** the UI advances to the next track — new title, artist, artwork, progress restarts.
5. **Actual:** the progress bar sits pinned at 100 %, the track info never changes, and the UI is frozen. Spotify on the PC has already moved on. Only a manual button press or a page refresh recovers it.

**Acceptance criteria:**

- [ ] Letting a track play to its end advances the UI to the next track within ~2 s, with no user interaction.
- [ ] This works for ten consecutive automatic track transitions without a refresh.
- [ ] It also works when consecutive tracks have identical durations.
- [ ] It also works when Spotify returns `204 No Content` during the inter-track gap.
- [ ] There is no code path in which the sync loop can be stopped while the page is mounted.
- [ ] Track transitions are detected by comparing the server's `trackId` between syncs, not by a local counter reaching `durationMs`.

**Recommended fix:**

Split the two timers apart and give them different lifetimes. The sync loop is infrastructure and must be unconditional; only the cosmetic tick is conditional.

```ts
// Sync loop: mounted for the lifetime of the page. Never stopped by playback state.
useEffect(() => {
  let cancelled = false;
  const poll = async () => {
    if (cancelled) return;
    await syncPlaybackState();
  };
  void poll();
  const id = setInterval(() => void poll(), isPlayingRef.current ? ACTIVE_SYNC_MS : IDLE_SYNC_MS);
  return () => { cancelled = true; clearInterval(id); };
}, [syncPlaybackState, isPlaying]);
```

- Delete the track-end branch from the tick callback entirely. Nothing about track transitions should be inferred locally.
- Detect a transition in `syncPlaybackState` / the reducer: if the incoming `trackId` differs from the current one, that is a new track — reset progress from the server value.
- The local tick's only remaining job is smoothing the progress bar between syncs. It may stop when `isPlaying` is false. It must never stop the sync loop.

## 1.2 — No polling at all while paused

**Priority:** P0 · **File:** `frontend/src/hooks/useProgressTimer.ts`

**Summary:** Whenever the app believes playback is stopped, it stops asking Spotify anything at all — so it can never discover that playback resumed.

**Root cause:** The effect starts timers only when `isPlaying && durationMs > 0`, and the sync interval body additionally re-checks `isPlayingRef.current` before syncing. This is what turns 1.1 from a glitch into a permanent wedge, and it separately means playback started from the PC is invisible to the Pi.

**Reproduction:**

1. Open the app on the Pi with nothing playing. The UI shows "No track playing".
2. Start playback from the Spotify desktop client on the PC.
3. **Expected:** the Pi picks up the new track within a few seconds.
4. **Actual:** the Pi shows "No track playing" indefinitely until manually refreshed.

**Acceptance criteria:**

- [ ] The app polls continuously regardless of playback state.
- [ ] Starting playback on the PC is reflected on the Pi within one idle poll interval.
- [ ] Pausing on the PC is reflected on the Pi within one idle poll interval.
- [ ] The idle interval is slower than the active interval to limit API cost — suggested 3 s active, 8–10 s idle.
- [ ] The interval is the *only* thing gated on `isPlaying`; whether polling happens at all is not.

## 1.3 — Derive progress from a timestamp anchor instead of accumulating deltas

**Priority:** P1 · **Files:** `frontend/src/hooks/useProgressTimer.ts`, `frontend/src/context/PlaybackContext.tsx`

**Summary:** The progress bar accumulates `performance.now()` deltas into reducer state. Chromium throttles `setInterval` to ≥1 s for hidden pages and clamps timers hard when the Pi's display blanks — both routine for a kiosk. On wake, one enormous `deltaMs` is applied in a single dispatch, which can shove `progressMs` past `durationMs` mid-track.

**Acceptance criteria:**

- [ ] Progress is computed as `anchorProgressMs + (performance.now() - anchorAt)`, clamped to `[0, durationMs]`.
- [ ] The anchor is reset on every successful server sync and on every seek.
- [ ] The `PROGRESS_TICK` action and its delta-accumulating reducer case are removed.
- [ ] Blanking the Pi's display for five minutes and waking it shows correct progress within one sync interval — not a wildly wrong value, and not a frozen UI.
- [ ] The progress bar still updates smoothly at roughly 50 ms granularity while playing.

**Recommended fix:** store `{ anchorProgressMs, anchorAt, isPlaying }` and compute the displayed value at render. A `requestAnimationFrame` loop (or a 50 ms interval used purely to force a re-render) drives repaints; because the value is derived rather than accumulated, a throttled or slept tab self-corrects on the very next frame.

## 1.4 — Optimistic play/pause visibly flips back

**Priority:** P1 · **File:** `frontend/src/context/PlaybackContext.tsx`

**Root cause:** `play()` and `pause()` set `isPlaying` optimistically, then schedule a sync 100 ms later. Spotify has typically not applied the command yet, so that sync reports the old value and the button flips back — then flips forward again on the next poll.

**Acceptance criteria:**

- [ ] Pressing play or pause changes the button once and it stays changed.
- [ ] A command failure still reverts the optimistic update and surfaces an error.
- [ ] Server state is suppressed for a bounded window (~1.5 s) after a command, or the sync polls until the state actually changes with a bounded retry count.
- [ ] The same suppression protects an in-flight seek from being stomped by a sync (`SYNC_STATE` currently overwrites `progressMs` unconditionally).

## 1.5 — Overlapping syncs can resolve out of order

**Priority:** P1 · **Files:** `frontend/src/context/PlaybackContext.tsx`, `frontend/src/services/spotifyService.ts`

**Root cause:** `syncPlaybackState` has no `AbortController` and no request-generation counter. A slow response can land after a fresher one and overwrite good state with stale state.

**Acceptance criteria:**

- [ ] Every async write into the playback reducer is guarded by a monotonically increasing request ID; responses older than the newest issued request are discarded.
- [ ] In-flight syncs are aborted on unmount — no `setState`-after-unmount warnings.
- [ ] `changePlaylist`'s cumulative `await new Promise(setTimeout)` ladder (100/300/600/1000 ms, blocking for 2 s and firing four full syncs) is replaced by a bounded poll-until-changed that stops as soon as the context URI matches.

## 1.6 — Volume is read from the server exactly once

**Priority:** P1 · **File:** `frontend/src/hooks/useVolumeControl.ts`

**Root cause:** A `hasInitialized` ref means `initialVolume` is adopted only on first render. Change the volume on the PC and the Pi's slider is permanently wrong. Additionally, `initialState.volumePercent` is a fabricated `50`, so before the first sync lands the slider shows a value that was never real — and the first drag jumps actual volume to that neighbourhood.

**Acceptance criteria:**

- [ ] The slider tracks server volume whenever the user is not actively dragging and no debounced write is in flight.
- [ ] Changing volume on the PC is reflected on the Pi within one sync interval.
- [ ] The 300 ms debounce, the optimistic update, the rollback-on-error, and the mute/restore behaviour are all preserved exactly.
- [ ] The slider renders a neutral/disabled state until real volume data arrives, rather than a fabricated 50. **This must not alter the rendered markup or classes** — only the value bound to it.

## 1.7 — A 204, ad, or podcast blanks the UI

**Priority:** P2 · **Files:** `frontend/src/context/PlaybackContext.tsx`, `backend/.../SpotifyPlaybackService.cs`

**Root cause:** `GetCurrentlyPlayingAsync` returns `null` on 204, and `ParseCurrentTrack` returns `null` when `item` is absent — which is what Spotify sends during ads. `SYNC_STATE` then unconditionally writes `currentTrack: null`, so `NowPlaying` flashes its "No track playing" placeholder during every inter-track gap and every ad break.

**Acceptance criteria:**

- [ ] A transient `null` track does not clear the displayed track; the last known track is retained.
- [ ] The placeholder appears only when playback is genuinely stopped, confirmed across at least two consecutive syncs.
- [ ] Ad breaks do not blank the UI.

---

# Phase 2 — Auth: make the session survive (P0)

The four P0 items here are independent. Fixing any one alone will **not** stop the logouts — 2.1 and 2.2 in particular produce the identical one-hour symptom from opposite directions.

## 2.1 — Session cookie expires after exactly one hour and is never renewed

**Priority:** P0 · **File:** `backend/src/SpotifyController.Api/Controllers/AuthController.cs`

**Root cause:** `SetSessionCookie` sets `MaxAge = TimeSpan.FromHours(1)`, written once at login and never refreshed. Sixty minutes later the browser drops it, `/api/auth/me` returns 401, and the kiosk bounces to the login screen. The server-side refresh token is perfectly healthy and completely irrelevant — the client no longer has anything to present.

**Reproduction:**

1. Log in successfully. Note the time.
2. Leave the app open and idle, touching nothing.
3. After ~60 minutes, interact with the app or let it poll.
4. **Expected:** still logged in.
5. **Actual:** redirected to the login screen. Browser devtools → Application → Cookies confirms `spotify_session` is gone.

**Acceptance criteria:**

- [ ] The session cookie survives well beyond the access token's one-hour lifetime — 30 days, or sliding renewal on each authenticated request.
- [ ] A logged-in kiosk stays logged in across a continuous 24-hour period with no interaction.
- [ ] `Logout` still clears the cookie immediately and completely.
- [ ] Cookie renewal does not fire on every single poll request in a way that adds a `Set-Cookie` header to hundreds of responses per minute — renew on a threshold (e.g. when less than half the lifetime remains).

## 2.2 — The server deletes sessions based on access-token expiry

**Priority:** P0 · **File:** `backend/src/SpotifyController.Infrastructure/Session/InMemorySessionManager.cs`

**Root cause:** `SessionEntry.ExpiresAt` is set from `tokens.ExpiresIn` — the Spotify **access token** lifetime, ~3600 s. `CleanupExpiredSessions` removes every session where `now >= entry.ExpiresAt`, and runs every 10 minutes.

So roughly an hour after the last refresh, the cleanup sweep destroys the session **including the long-lived refresh token that exists precisely to survive that moment**. This is the same symptom as 2.1 arriving from the server side; fixing only the cookie will not stop the logouts.

**Acceptance criteria:**

- [ ] Session lifetime is tracked separately from access-token expiry.
- [ ] `SessionEntry` distinguishes `AccessTokenExpiresAt` (used only to decide when to refresh) from a session lifetime (`LastAccessedAt` + idle timeout, or an absolute expiry measured in days).
- [ ] The cleanup sweep removes sessions on the *session* lifetime only, never on token expiry.
- [ ] A session that has been idle for two hours still works — the next request refreshes the access token transparently and succeeds.
- [ ] `IsTokenExpired` keeps its 60-second safety margin. Consider promoting the margin to a named constant.

## 2.3 — In-memory sessions mean every reboot forces a re-login

**Priority:** P0 · **Files:** `backend/src/SpotifyController.Infrastructure/Session/*`, `DependencyInjection.cs`

**Root cause:** The session store is a `ConcurrentDictionary` in a singleton. Any `systemctl restart`, any crash caught by `Restart=on-failure`, and every reboot wipes it. On a device whose entire purpose is to boot unattended into a working state, this guarantees a login prompt on every power cycle.

**Reproduction:**

1. Log in on the Pi. Confirm playback controls work.
2. `sudo systemctl restart spotify-controller`
3. Reload the kiosk page.
4. **Expected:** still logged in.
5. **Actual:** login screen.

**Acceptance criteria:**

- [ ] The refresh token is persisted to disk and rehydrated on startup.
- [ ] After a backend restart or a full reboot, the app comes back already authenticated with no user interaction.
- [ ] The persisted token is encrypted at rest via ASP.NET Core Data Protection — not written as plaintext JSON.
- [ ] The persistence path is configurable and defaults to somewhere sensible next to the binary; the file is created with restrictive permissions.
- [ ] `ISessionManager` gains persistence behind the existing interface. Controllers do not change. Introduce `IPersistentTokenStore` in Core with the file implementation in Infrastructure.
- [ ] A corrupt or unreadable store file logs a warning and starts clean — it must never prevent the app from starting.

## 2.4 — Any transient failure destroys the session outright

**Priority:** P0 · **File:** `backend/src/SpotifyController.Api/Controllers/SpotifyControllerBase.cs`

**Root cause:** Both `GetValidatedTokenAsync` and `TryRefreshTokenAsync` end in `catch (Exception ex) { … SessionManager.RemoveSession(sessionId); ClearSessionCookie(); return null; }`.

That `catch (Exception)` swallows `TaskCanceledException` (client navigated away, request cancelled, HTTP timeout), `HttpRequestException` from a momentary DNS or Wi-Fi drop, and any Spotify 5xx — and responds by permanently deleting the session. A two-second network hiccup on the Pi's Wi-Fi logs the user out for good.

**Reproduction:**

1. Log in on the Pi and confirm playback works.
2. Disconnect the Pi's network for ~10 seconds while the app is polling. Reconnect.
3. **Expected:** polling resumes, still logged in, perhaps a transient error banner.
4. **Actual:** logged out. The session is gone server-side and cannot be recovered without a full re-auth.

**Acceptance criteria:**

- [ ] A session is destroyed **only** when Spotify explicitly rejects the refresh token — HTTP 400 with `error: "invalid_grant"`.
- [ ] Network errors, timeouts, cancellations, and Spotify 5xx leave the session fully intact and return `503 Service Unavailable`.
- [ ] Disconnecting the Pi's network for 30 seconds and reconnecting leaves the user logged in, with polling resuming automatically.
- [ ] `OperationCanceledException` is never treated as an auth failure.
- [ ] `RefreshTokenAsync` throws a typed exception carrying the Spotify status code and error code, so callers can distinguish "the grant is dead" from "the network hiccuped".

## 2.5 — Concurrent refreshes race each other

**Priority:** P1 · **Files:** `InMemorySessionManager.cs`, `SpotifyControllerBase.cs`

**Root cause:** The frontend fires at least two authenticated requests in parallel every sync (plus a third for playlist images). When the access token crosses the 60 s threshold, several requests observe `IsTokenExpired == true` simultaneously and each independently calls `RefreshTokenAsync`. Last write to `UpdateTokens` wins; the others may write a token Spotify has already superseded. And if any one of those parallel refreshes fails, 2.4 fires and deletes the session out from under the ones that succeeded.

**Acceptance criteria:**

- [ ] Refresh is serialised per session — a `SemaphoreSlim` keyed by session ID.
- [ ] Inside the lock, re-check expiry: callers that lost the race reuse the winner's fresh token instead of refreshing again.
- [ ] Ten concurrent requests arriving exactly at the expiry boundary produce exactly **one** call to Spotify's token endpoint. Verify from the logs.
- [ ] Semaphores are cleaned up with their sessions — no unbounded dictionary growth.

## 2.6 — Non-401 errors are treated as auth failures

**Priority:** P1 · **Files:** all services in `SpotifyController.Infrastructure/Services/`, both controllers

**Root cause:** The services throw a bare `HttpRequestException` for *every* non-success status. The controllers `catch (HttpRequestException)` and interpret it as "token expired — refresh and retry".

So `404 NO_ACTIVE_DEVICE` (routine — it happens every time the PC's Spotify client idles out), `403`, and `502` all trigger a pointless token refresh. If that refresh then fails, 2.4 deletes the session. **A device being idle should not be able to log you out.**

**Acceptance criteria:**

- [ ] A typed `SpotifyApiException` carries `StatusCode` and Spotify's error message; services throw it instead of bare `HttpRequestException`.
- [ ] The refresh-and-retry path is gated on `401 Unauthorized` **only**.
- [ ] `404` with `NO_ACTIVE_DEVICE` maps to a distinct, actionable response — `409 Conflict` with a clear message — not a 500 and not a refresh.
- [ ] The frontend surfaces "No active Spotify device — start playback on your PC" for that case, using the existing `ErrorMessage` component with no styling changes.
- [ ] Playing with the PC's Spotify client closed produces that clear message and **does not** log the user out.

## 2.7 — Rate-limit handling

**Priority:** P1 · **Files:** `SpotifyPlaybackService.cs`, `SpotifyPlaylistService.cs`, `frontend/src/services/spotifyService.ts`

**Root cause (backend):** `response.Headers.RetryAfter?.Delta?.Seconds` reads the *seconds component* of a `TimeSpan`, not the total. `Retry-After: 90` yields `30`; `Retry-After: 3600` yields `0`.

**Root cause (frontend):** `spotifyService` never inspects the status code or the `Retry-After` header, so on a 429 the poller keeps hammering at the same rate and deepens the limit.

**Acceptance criteria:**

- [ ] `Retry-After` is computed as `(int)delta.TotalSeconds`, with a sane floor and ceiling.
- [ ] `CheckRateLimit` is defined once and shared, not duplicated across two services.
- [ ] On a 429 the frontend stops polling for the advertised duration, then resumes with exponential backoff.
- [ ] The user sees a clear "Rate limited by Spotify, retrying in Ns" message via the existing `ErrorMessage` component.
- [ ] A sustained 429 does not produce an infinite tight retry loop.

## 2.8 — Reduce polling cost

**Priority:** P1 · **Files:** `SpotifyPlaybackService.cs`, `PlaybackController.cs`, `frontend/src/context/PlaybackContext.tsx`

**Root cause:** Each sync fires `/state` and `/currently-playing`, and `/currently-playing` internally calls the Artists endpoint *every single time* to re-fetch an artist image that has not changed. That is ~1 Spotify request per second, sustained, forever — which is what makes 2.7 inevitable rather than hypothetical.

**Acceptance criteria:**

- [ ] A single `GET /api/playback/snapshot` returns playback state, current track, and device info in one response, backed by one Spotify `/me/player` call.
- [ ] Artist images are cached server-side by artist ID (`IMemoryCache`, ~1 hour), so the Artists endpoint is hit once per artist rather than once per poll.
- [ ] Steady-state polling costs **one** Spotify request per sync interval, down from three.
- [ ] The old endpoints may remain for compatibility, but the frontend uses only the snapshot.
- [ ] Verify from the backend logs that a 60-second idle period produces the expected small number of Spotify calls.

## 2.9 — OAuth robustness

**Priority:** P2 · **Files:** `AuthController.cs`, `SpotifyAuthService.cs`, `frontend/src/pages/CallbackPage.tsx`

**Acceptance criteria:**

- [ ] The `oauth_state` cookie TTL is raised from 10 minutes to ~30, and an expired-state failure produces a message that names the actual cause ("Login took too long, please try again") rather than the CSRF-flavoured one.
- [ ] `LoginUrlResponse` no longer returns `State` to the client. The cookie is the authoritative copy and the frontend reads the echoed value from the URL.
- [ ] `CallbackPage` no longer resets `hasExchanged.current = false` on failure — an authorization code is single-use, and retrying it just replaces one clear error with a confusing second one.
- [ ] The full login flow still works end to end.

---

# Phase 3 — Structural cleanup (P1/P2)

These are the conditions that let the Phase 1 and 2 bugs exist in thirteen places instead of one. Do them after the fixes land and are verified, not before.

## 3.1 — Collapse the duplicated controller error handling

**Priority:** P1 · **Files:** `SpotifyControllerBase.cs`, `PlaybackController.cs`, `PlaylistsController.cs`

Every action repeats the same ~30-line shape — validate token, try, catch rate limit, catch `HttpRequestException`, refresh, retry, catch rate limit again, catch `Exception`, log, 500 — thirteen near-identical times, roughly 700 lines.

**Acceptance criteria:**

- [ ] A single generic helper on `SpotifyControllerBase` encapsulates validate → execute → 401-refresh-retry → map exception to status.
- [ ] Every action in both controllers is reduced to a few lines that describe only what it does.
- [ ] The 401 retry happens exactly once, never in a loop.
- [ ] Behaviour is unchanged apart from the corrections mandated by 2.4 and 2.6.
- [ ] Line count across the two controllers drops by at least 60 %.

**Recommended shape:**

```csharp
protected async Task<IActionResult> ExecuteAsync<T>(
    Func<string, CancellationToken, Task<T>> operation,
    Func<T, IActionResult> onSuccess,
    CancellationToken cancellationToken);
```

Consider going further: move token attachment and 401 retry into a `DelegatingHandler` registered on the typed clients, and map exceptions to status codes in middleware. That removes the concern from the controllers entirely. **Propose the approach and get approval before implementing** — this is the largest structural change in the refactor.

## 3.2 — Replace hand-rolled `JsonElement` parsing with typed DTOs

**Priority:** P1 · **Files:** `SpotifyPlaybackService.cs`, `SpotifyPlaylistService.cs`, `SpotifyAuthService.cs`

About 200 lines walk raw `JsonElement` trees, and several calls use `GetProperty` (which throws) rather than `TryGetProperty` — `ParsePlaybackState` does this for `is_playing`, `shuffle_state`, `repeat_state`, and the `device` sub-object. Spotify legitimately omits those fields for podcast episodes, ads, and restricted contexts, so each one is a live 500.

**Acceptance criteria:**

- [ ] Internal `record` DTOs in `Infrastructure/Models/` mirror the Spotify response shapes, deserialised with `JsonNamingPolicy.SnakeCaseLower`.
- [ ] No `GetProperty` call can throw on a well-formed but partial Spotify response.
- [ ] Playing a **podcast episode** returns a sensible response instead of a 500.
- [ ] An **ad break** returns a sensible response instead of a 500.
- [ ] The public `Core` DTOs consumed by the frontend do not change shape — the frontend's `models/` files stay as they are.

## 3.3 — Cross-cutting backend hygiene

**Priority:** P2

**Acceptance criteria:**

- [ ] `AddProblemDetails()` and an `IExceptionHandler` replace the ad-hoc `new { Error = "…" }` payloads. Keep the response body shape the frontend already parses, or update both sides together.
- [ ] `SpotifyOptions` is validated with `.ValidateDataAnnotations().ValidateOnStart()` — a missing `ClientId` or `ClientSecret` fails fast at startup with a clear message instead of producing a broken authorize URL.
- [ ] `AddStandardResilienceHandler()` (or an explicit Polly policy) is applied to the typed clients, so transient Spotify failures are retried at the HTTP layer rather than propagating into session-handling code.
- [ ] `InMemorySessionManager._cleanupTimer` is renamed to match the project's PascalCase convention.
- [ ] All private fields set only in the constructor are `readonly`.
- [ ] Dead code removed: `ISessionManager.SessionExists`, `frontend/src/pages/HomePage.tsx`. Keep `PlaybackStateResponse.RepeatState` only if 3.5 is implemented.
- [ ] `SpotifyPlaybackService` sends `"{}"` or no body at all, never `string.Empty` with `Content-Type: application/json`.

## 3.4 — Tests

**Priority:** P2 · **New:** `backend/tests/SpotifyController.Tests/`

There are currently no tests, and the three highest-risk pieces of logic are exactly where the P0 bugs live.

**Acceptance criteria:**

- [ ] An xUnit project is added to the solution.
- [ ] `InMemorySessionManager`: session survives access-token expiry (2.2); cleanup removes only genuinely dead sessions; concurrent refresh is serialised (2.5).
- [ ] Refresh error handling: `invalid_grant` destroys the session; network errors and 5xx do not (2.4).
- [ ] Spotify response parsing: partial payloads, podcast episodes, and ad responses do not throw (3.2).
- [ ] `Retry-After` parsing: `90` yields `90`, not `30` (2.7).
- [ ] Frontend: the playback reducer's track-transition logic is covered — same duration, `null` track, out-of-order sync.
- [ ] `dotnet test` passes.

## 3.5 — Device selection (optional, needs approval)

**Priority:** P2 · **New UI — approval required before implementing**

`GET /api/playback/devices` is fully implemented and never called. Meanwhile every command targets Spotify's implicit "active device", so when the PC's client idles out the appliance is dead until you walk over and touch the PC.

This is the one item in this document that **adds UI**, which directly conflicts with the "UI does not change" constraint. Do not implement it as part of this refactor. Propose a design, get explicit approval, and treat it as separate follow-up work.

Backend groundwork that does **not** touch the UI is in scope now:

- [ ] Commands accept an optional `deviceId` and forward it as `device_id` to Spotify.
- [ ] A `PUT /api/playback/transfer` endpoint wraps Spotify's transfer-playback call.

---

# Phase 4 — Deployment and documentation

## 4.1 — The backend binds loopback only

**Priority:** P1 · **File:** `deploy/spotify-controller.service`

The unit sets `ASPNETCORE_ENVIRONMENT` and `DOTNET_gcServer` but no URL binding. With no `ASPNETCORE_URLS`, no `urls` key, and no `UseUrls`, Kestrel falls back to `http://localhost:5000` — **loopback only**. The README's claim that the app is reachable at `http://<pi-ip>:5000` from other devices is therefore false.

**Acceptance criteria:**

- [ ] The unit sets `Environment=ASPNETCORE_URLS=http://0.0.0.0:5000`.
- [ ] `curl http://<pi-ip>:5000/api/health` succeeds from another machine on the LAN.
- [ ] The README states plainly that LAN access serves the UI but that **login only works from the Pi itself**, because the OAuth redirect URI is a fixed origin (see 4.2).

## 4.2 — Redirect URI guidance contradicts itself

**Priority:** P1 · **Files:** `README.md`, `deploy/setup-pi.sh`, `deploy/build-for-pi.sh`

`README.md:236` and `build-for-pi.sh:48` say `http://127.0.0.1:5000/callback`. `setup-pi.sh:54,57` says `http://<this-pi-ip>:5000/callback`. Both cannot be right, and the choice has real consequences: the `oauth_state` cookie is set on whichever host the browser used, so a mismatch between the browsing origin and the redirect origin fails state validation every time.

**Acceptance criteria:**

- [ ] All three sources state the same redirect URI.
- [ ] The docs explain the constraint once, explicitly: the browsing origin and the redirect origin must match, and that origin must be registered in the Spotify dashboard.
- [ ] The kiosk `.desktop` entry's URL matches the documented origin.
- [ ] A short troubleshooting note covers "Invalid OAuth state" and names origin mismatch as the usual cause.

## 4.3 — Hardcoded `angel` user

**Priority:** P2 · **Files:** `deploy/setup-pi.sh`, `deploy/spotify-controller.service`

The username is baked into `User=`, `WorkingDirectory=`, `ExecStart=`, and the autostart path `/home/angel/.config/autostart`. Nothing documents this, so anyone else deploying must find and edit three files.

**Acceptance criteria:**

- [ ] `setup-pi.sh` derives the target user from `${SUDO_USER:-$USER}` or accepts it as an argument.
- [ ] The systemd unit is templated at install time rather than shipped with a hardcoded path.
- [ ] The README notes the assumption if any hardcoding remains.

## 4.4 — Kiosk starts before the backend is ready

**Priority:** P2 · **File:** `deploy/spotify-kiosk.desktop`

The autostart entry does `sleep 5 && chromium-browser … http://127.0.0.1:5000`. A fixed sleep is a race: on a cold boot the .NET app may not be listening yet, and Chromium lands on a connection-refused page and stays there.

**Acceptance criteria:**

- [ ] The kiosk waits for `/api/health` to return 200 before launching, with a bounded timeout.
- [ ] A cold boot reliably lands on the app, not an error page. Verify across five consecutive reboots.

## 4.5 — README corrections

**Priority:** P1 · **File:** `README.md`

Verified against the actual route attributes:

- [ ] `POST /api/playback/play` → **`PUT`**
- [ ] `POST /api/playback/pause` → **`PUT`**
- [ ] `PUT /api/playlists/{id}/play` **does not exist** — remove it. The real endpoint is `PUT /api/playback/playlist` with `{ playlistId }` in the body.
- [ ] Add the missing endpoints: `GET /api/playback/currently-playing`, `PUT /api/playback/restart`, `GET /api/playlists/{id}/image`.
- [ ] Auth flow step 7 says the user lands on `HomePage`; the route renders `PlaybackPage`, and `HomePage` is dead code.
- [ ] Correct the LAN-access claim in the Pi deployment section (4.1) and the redirect-URI guidance (4.2).
- [ ] Add any endpoints introduced by this refactor — `/api/playback/snapshot`, `/api/playback/transfer`.
- [ ] Document the token persistence file: where it lives, what it contains, how to reset it.
- [ ] Add a troubleshooting section covering the four failure modes fixed here: hourly logout, logout after reboot, logout after a network blip, and UI frozen at the end of a track.

---

## Execution order

1. **Phase 1** — playback polling. Highest user impact, lowest risk, entirely frontend. Verify on the Pi before continuing.
2. **Phase 2** — auth durability. 2.1 through 2.4 must all land together; each alone leaves a logout path open.
3. **Phase 3** — structural cleanup, now that the correct behaviour is pinned down.
4. **Phase 4** — deployment and docs.

Report after each numbered item:

```
✅ [Item] complete
   Modified: [file list]
   Build: [pass/fail]
   Verified: [how it was tested]
```

## Definition of done

- [ ] Ten consecutive automatic track transitions with no user interaction and no refresh.
- [ ] Logged in continuously for 24 hours with no re-authentication.
- [ ] Backend restart and full Pi reboot leave the user logged in.
- [ ] A 30-second network outage does not log the user out.
- [ ] Playing with the PC's Spotify client closed shows a clear, actionable message and does **not** log the user out.
- [ ] Steady-state polling costs one Spotify request per interval, down from three.
- [ ] `dotnet build`, `npm run build`, and `dotnet test` all pass with zero warnings.
- [ ] Screenshots before and after are indistinguishable.
