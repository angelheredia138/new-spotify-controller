# Codebase Audit — Spotify Controller

**Date:** 2026-07-30
**Scope:** Full-stack audit of `backend/`, `frontend/`, `deploy/`, and documentation.
**Trigger:** Reported production bugs on the Raspberry Pi kiosk deployment — intermittent login failures, and playback UI freezing when a track ends instead of advancing to the next song.

---

## 1. What this application is

A single-user Spotify **remote control**. It does not play audio itself. It drives an existing Spotify Connect device (the user's main PC) through the Spotify Web API, and is designed to run fullscreen on a Raspberry Pi as an always-on desk appliance.

The Pi boots → systemd starts the .NET backend → a Chromium kiosk autostart entry opens the SPA fullscreen → the user taps controls on the Pi's touchscreen → the backend proxies commands to Spotify → Spotify applies them to the PC.

Because it is an appliance, two properties matter far more than they would in a normal web app:

- **The session must survive indefinitely.** Nobody wants to re-authenticate a wall-mounted screen.
- **State must be pulled continuously.** The Pi is not the source of truth; the PC is. The UI has to keep polling to stay honest.

Both of these properties are currently broken. They are the direct cause of the two reported bugs.

## 2. Tech stack

| Layer | Technology |
| --- | --- |
| Frontend | React 19, TypeScript 5.9, Vite 7, Tailwind CSS 4, React Router 7, Lucide React |
| Backend | ASP.NET Core 8 Web API (C#), controllers + typed `HttpClient` |
| Architecture | Clean Architecture — `Api` / `Core` / `Infrastructure` |
| Session | Custom in-memory `ConcurrentDictionary` store, httpOnly cookie |
| Auth | Spotify OAuth 2.0 Authorization Code (confidential client) |
| Deployment | Self-contained `linux-arm64` publish, systemd unit, Chromium kiosk `.desktop` autostart |
| Tests | **None** |

### Project layout

```
backend/src/
  SpotifyController.Api/            Controllers, Program.cs, CORS, static file hosting
  SpotifyController.Core/           Interfaces, DTOs, SpotifyOptions, SpotifyConstants, exceptions
  SpotifyController.Infrastructure/ Service implementations, InMemorySessionManager, DI registration
frontend/src/
  context/    AuthContext, PlaybackContext (useReducer)
  hooks/      useAuth, usePlayback (re-exports), useProgressTimer, useVolumeControl
  services/   authService, spotifyService (fetch wrappers)
  pages/      LoginPage, CallbackPage, PlaybackPage, HomePage (dead)
  components/ playback/* + ErrorMessage, LoadingSpinner
deploy/       build-for-pi.sh, setup-pi.sh, systemd unit, kiosk .desktop
```

## 3. How it works today

### Auth flow

1. `AuthProvider` mounts → `GET /api/auth/me`. 401 → `LoginPage`.
2. Click login → `GET /api/auth/login-url`. The backend generates a random `state`, sets it as a 10-minute httpOnly `oauth_state` cookie, and returns the Spotify authorize URL.
3. Browser redirects to Spotify → user consents → Spotify redirects to `RedirectUri` (`/callback?code=…&state=…`), served by the SPA fallback.
4. `CallbackPage` reads `code` and `state` from the URL and POSTs to `/api/auth/callback?state=…` with `{ code }`.
5. Backend compares the query `state` against the `oauth_state` cookie, exchanges the code for tokens, stores them in the in-memory session store, and sets a `spotify_session` httpOnly cookie.
6. Every subsequent request carries the cookie. `SpotifyControllerBase.GetValidatedTokenAsync` looks up the session, refreshes the access token if it is within 60 s of expiry, and hands the access token to the service layer.

### Playback flow

1. `PlaybackPage` mounts → `syncPlaybackState()`.
2. `syncPlaybackState` fires `GET /api/playback/state` and `GET /api/playback/currently-playing` in parallel, then dispatches one `SYNC_STATE` action. If the context URI is a playlist, it additionally fetches the playlist cover image.
3. `useProgressTimer` starts two intervals while `isPlaying` is true: a 50 ms local tick that advances `progressMs` using `performance.now()` deltas, and a 3 s interval that re-runs `syncPlaybackState()` to correct drift.
4. Control buttons call `spotifyService`, optimistically update the reducer, and schedule a sync 100 ms later.

---

## 4. Findings

Severity: **P0** breaks the app in normal use · **P1** causes wrong behaviour or user-visible failures · **P2** maintainability and correctness debt.

### 4.1 Playback — "the song ends and it never advances"

#### P0-1 · Track-end handling kills the only polling loop, permanently

`frontend/src/hooks/useProgressTimer.ts:41-97`

`stopTimers()` clears **both** the 50 ms tick **and** the 3 s sync interval. The track-end branch inside the tick callback calls `stopTimers()` and then fires a single `syncPlaybackState()`.

The only thing that can ever restart those timers is the effect at line 88, whose dependency array is `[isPlaying, durationMs]`. So restarting depends entirely on that one sync producing a change in `isPlaying` or `durationMs`.

That sync fires at the exact instant the local counter reaches the track duration — which is precisely when Spotify's `/me/player` is least reliable. Three outcomes, all terminal:

| Spotify returns | Resulting state | Effect deps change? | Result |
| --- | --- | --- | --- |
| Still the old track (`is_playing: true`, progress ≈ duration) — the common case, Spotify lags a beat | `isPlaying` still `true`, `durationMs` unchanged | **No** | Timers never restart. **Dead.** |
| Next track, coincidentally the same duration | `isPlaying` still `true`, `durationMs` unchanged | **No** | Timers never restart. **Dead.** |
| `204 No Content` during the inter-track gap | `isPlaying` → `false`, `durationMs` → `0` | Yes → `stopTimers()` | No polling at all. **Dead.** |

In every case polling stops permanently and the UI freezes at the end of the track while the PC happily plays on. Only a manual button press or a page refresh recovers it. **This is the reported bug.**

#### P0-2 · There is no polling whatsoever while paused

`useProgressTimer.ts:88-97` starts the sync interval only when `isPlaying && durationMs > 0`, and the interval body itself re-checks `isPlayingRef.current`. So whenever the app believes playback is stopped, it stops asking Spotify anything.

This is what makes P0-1 unrecoverable rather than merely a glitch: once the app has wedged into a "not playing" belief, nothing will ever correct it. It also means starting playback from the PC is invisible to the Pi.

A remote control for a device it does not own must poll unconditionally — slower when idle, faster when active, but never zero.

#### P1-3 · Track transitions are inferred from a local counter instead of the server

The end-of-track condition is `progressRef.current >= durationRef.current`, where `progressMs` is a locally accumulated sum of `performance.now()` deltas, clamped by the reducer to `Math.min(progress + delta, durationMs)` (`PlaybackContext.tsx:136-142`). The clamp guarantees the counter latches exactly on `durationMs` and stays there, so the condition, once true, is true forever.

Track changes should be detected by comparing the server's `trackId` between syncs. The local timer should exist only to smooth the progress bar between polls, and should never be load-bearing for control flow.

#### P1-4 · Chromium timer throttling on the Pi trips the end-of-track branch early

Chromium throttles `setInterval` to ≥1 s for hidden pages and clamps timers aggressively when the display blanks — both routine on a Pi kiosk. On wake, the tick applies one very large `deltaMs` in a single dispatch, which can push `progressMs` past `durationMs` mid-track and immediately trigger the P0-1 dead-end.

Progress should be derived at render time from a timestamp anchor (`anchorProgressMs + (performance.now() - anchorAt)`), re-anchored on every server sync, so a throttled or slept tab self-corrects instead of accumulating error.

#### P1-5 · Polling costs three Spotify calls every three seconds, with no backoff

`syncPlaybackState` issues `/state` and `/currently-playing` in parallel, and `/currently-playing` internally makes a third call to the Artists endpoint on *every* invocation to re-fetch an artist image that has not changed (`SpotifyPlaybackService.cs:172`, `FetchArtistImageAsync`). That is ~1 Spotify request per second, sustained, forever.

That will eventually earn a 429. When it does there is no recovery path: the frontend never inspects the status code or `Retry-After`, so it keeps hammering at the same rate and deepens the limit.

Fixes: collapse to a single `/api/playback/snapshot` endpoint, cache artist images by artist ID, and honour `Retry-After` with exponential backoff on the client.

#### P1-6 · `Retry-After` is computed from the wrong TimeSpan property

`SpotifyPlaybackService.cs:255` and `SpotifyPlaylistService.cs:135`:

```csharp
var retryAfter = response.Headers.RetryAfter?.Delta?.Seconds ?? 1;
```

`TimeSpan.Seconds` is the *seconds component*, not the total. `Retry-After: 90` yields `30`; `Retry-After: 3600` yields `0`. Must be `(int)delta.TotalSeconds`.

#### P1-7 · Optimistic play/pause fights the poller

`PlaybackContext.tsx:226-253` sets `isPlaying` optimistically, then schedules a sync 100 ms later. Spotify has typically not applied the command yet, so that sync reports the *old* value and the button visibly flips back — then flips forward again on the next 3 s sync. The result is a double-blink on every play/pause.

Commands need a short suppression window (~1–2 s) during which server state does not overwrite the optimistic value, or a poll-until-changed loop with a bounded retry count.

#### P1-8 · Overlapping syncs can resolve out of order

`syncPlaybackState` has no `AbortController` and no request-generation counter. Under the 3 s cadence plus command-triggered syncs, a slow response can land after a fresher one and overwrite good state with stale state. Every async write into the reducer should be guarded by a monotonically increasing request ID.

#### P1-9 · Volume is read from the server exactly once, then never again

`useVolumeControl.ts:38-48` guards the sync with a `hasInitialized` ref, so `volumePercent` from the context is adopted only on first render. Change the volume on the PC and the Pi's slider is permanently wrong. Worse, `initialState.volumePercent` is `50` (`PlaybackContext.tsx:106`), so before the first sync lands the slider shows a fabricated 50 and the first drag jumps real volume to that neighbourhood.

The slider should track server state whenever the user is not actively dragging and no debounced write is in flight.

#### P1-10 · No device targeting — commands fail whenever the PC's client goes idle

Every command targets Spotify's implicit "active device". When the PC's Spotify client idles out there is no active device, and Spotify replies `404 NO_ACTIVE_DEVICE`. The app has no way to transfer playback, and `GET /api/playback/devices` — the one endpoint that could fix it — is implemented on the backend but never called by the frontend.

For a remote control this is a core capability gap: the appliance is dead until you walk over and touch the PC. Needs a device picker and an optional `device_id` on commands.

#### P2-11 · A 204/ad/podcast response blanks the UI

`GetCurrentlyPlayingAsync` returns `null` on 204 and `ParseCurrentTrack` returns `null` when `item` is absent (true during ads, `currently_playing_type: "ad"`). `SYNC_STATE` then unconditionally writes `currentTrack: null`, so `NowPlaying` flashes "No track playing" during every inter-track gap and every ad. The last known track should be retained until a genuinely new one arrives.

#### P2-12 · A seek in flight is stomped by the next sync

`SYNC_STATE` overwrites `progressMs` unconditionally, including in the window between an optimistic seek and Spotify applying it, so the progress thumb visibly snaps backward. Same suppression window as P1-7 applies.

#### P2-13 · `toggleShuffle` spends two Spotify calls to flip a boolean the client already knows

`SpotifyPlaybackService.ToggleShuffleAsync:83-110` does a GET of the full player state purely to read `shuffle_state`, then a PUT. The frontend already holds `shuffleState`. The endpoint should accept the desired state as a parameter (`PUT /api/playback/shuffle?state=true`).

The reducer-side revert (`PlaybackContext.tsx:296-300`) also closes over `state.shuffleState` from render scope — it happens to produce the right value today, but it is reading a stale variable to "restore" state, which is fragile.

#### P2-14 · Playback state is never reset on logout

`PlaybackProvider` sits above the router and is never cleared by `LOGOUT`. Track, playlists, and selected playlist survive a logout in memory.

---

### 4.2 Auth — "weird login issues"

There are four independent causes here. Any one of them alone would produce intermittent, hard-to-characterise logouts; together they compound.

#### P0-15 · The session cookie expires after exactly one hour and is never renewed

`AuthController.cs:210` — `MaxAge = TimeSpan.FromHours(1)`.

The cookie is written once, at login, and never refreshed. Sixty minutes later the browser drops it, `/api/auth/me` returns 401, and the kiosk bounces to the login screen. The server-side refresh token is healthy and completely irrelevant — the client no longer has anything to present.

For an always-on appliance this means a forced re-login every hour, on the hour, forever. The cookie needs a long lifetime (or sliding renewal on each authenticated request).

#### P0-16 · The server deletes sessions based on *access token* expiry

`InMemorySessionManager.cs:85-95`:

```csharp
if (Sessions.TryGetValue(key, out var entry) && now >= entry.ExpiresAt)
    Sessions.TryRemove(key, out _);
```

`ExpiresAt` is set from `tokens.ExpiresIn` — the Spotify **access token** lifetime, ~3600 s. The cleanup timer runs every 10 minutes. So roughly an hour after the last refresh, the cleanup sweep destroys the session **including the long-lived refresh token that exists specifically to survive that moment**.

This is the same one-hour symptom as P0-15 arriving from the opposite direction. Fixing only the cookie would not fix the logouts. A session needs its own lifetime (idle timeout or absolute, measured in days), tracked separately from token expiry.

#### P0-17 · Sessions are in-memory only — every reboot forces a re-login

`services.AddSingleton<ISessionManager, InMemorySessionManager>()` over a `ConcurrentDictionary`. Any `systemctl restart`, crash-with-`Restart=on-failure`, or reboot wipes every session. On a device whose entire purpose is to boot into a working state unattended, this guarantees a login prompt on every power cycle.

The refresh token should be persisted — encrypted (DPAPI-equivalent / ASP.NET Core Data Protection) in a file under the app directory is sufficient for a single-user appliance — and rehydrated on startup.

#### P0-18 · Any transient failure destroys the session outright

`SpotifyControllerBase.cs:76-82` and `:115-121` both do:

```csharp
catch (Exception ex)
{
    Logger.LogError(ex, "…");
    SessionManager.RemoveSession(sessionId);   // <- nuclear
    ClearSessionCookie();
    return null;
}
```

`catch (Exception)` here swallows `TaskCanceledException` (client navigated away, request cancelled), `HttpRequestException` from a momentary DNS or Wi-Fi blip, and Spotify 5xx — and responds by permanently deleting the session. A two-second network hiccup on the Pi's Wi-Fi logs the user out for good.

Sessions must only be destroyed when Spotify explicitly rejects the refresh token (`400 invalid_grant`). Everything else is a transient error and should surface as a 503 with the session left intact.

#### P1-19 · Concurrent refreshes race each other

The frontend fires at least two authenticated requests in parallel every 3 s (plus a third for playlist images). When the access token crosses the 60 s expiry threshold, several requests observe `IsTokenExpired == true` simultaneously and each independently calls `RefreshTokenAsync`. Last write to `UpdateTokens` wins; the others may write a token that Spotify has already superseded. If any one of those parallel refreshes fails, P0-18 fires and deletes the session out from under the ones that succeeded.

Refresh must be serialised per session — a `SemaphoreSlim` per session ID, with a double-check inside the lock so the losers reuse the winner's fresh token rather than refreshing again.

#### P1-20 · Non-401 errors are treated as auth failures

Services throw a bare `HttpRequestException` for *every* non-success status (`SpotifyPlaybackService.cs:136`, `:160`, `:189`, `:245`, etc.). The controllers then `catch (HttpRequestException)` and interpret it as "token expired — refresh and retry".

So a `404 NO_ACTIVE_DEVICE` (routine, see P1-10), a `403`, or a `502` from Spotify all trigger a pointless token refresh — and if that refresh happens to fail, P0-18 deletes the session. A device being idle should not be able to log you out.

The services need a typed exception carrying the status code, and the retry path must be gated on 401 specifically.

#### P1-21 · The systemd unit does not set `ASPNETCORE_URLS`

`deploy/spotify-controller.service` sets `ASPNETCORE_ENVIRONMENT` and `DOTNET_gcServer` but no URL binding. With no `ASPNETCORE_URLS`, no `urls` configuration key, and no `UseUrls`, Kestrel falls back to its default of `http://localhost:5000` — which binds the **loopback interface only**.

The README (step 5 of the Pi deployment) claims the app is reachable at `http://<pi-ip>:5000` from other devices on the network. It is not. Requires `Environment=ASPNETCORE_URLS=http://0.0.0.0:5000`.

#### P1-22 · The redirect URI makes LAN login impossible, and the docs contradict each other

`RedirectUri` is a fixed configuration string, documented as `http://127.0.0.1:5000/callback`. Log in from a phone at `http://<pi-ip>:5000` and Spotify redirects that phone to *its own* loopback address — nothing there. Even if the address were right, the `oauth_state` cookie was set on the `<pi-ip>` host and would not be presented to `127.0.0.1`. Login only ever works from a browser running on the Pi itself.

Meanwhile the documentation disagrees with itself:

| Source | Instruction |
| --- | --- |
| `README.md:236` | `RedirectUri` = `http://127.0.0.1:5000/callback` |
| `deploy/build-for-pi.sh:48` | `http://127.0.0.1:5000/callback` |
| `deploy/setup-pi.sh:54,57` | `http://<this-pi-ip>:5000/callback` |

Both cannot be correct. The constraint should be stated once, explicitly: pick one origin, register exactly that origin in the Spotify dashboard, and always reach the app at that origin.

#### P2-23 · `oauth_state` has a 10-minute TTL with no user-facing explanation

Sit on the login screen for more than 10 minutes before clicking through Spotify's consent screen and the state cookie is gone. The user gets "Invalid OAuth state. Please try logging in again." with no hint that time was the cause. Worth a longer TTL and a clearer message.

#### P2-24 · The `state` value is returned to the client unnecessarily

`LoginUrlResponse` carries `State` back in the JSON body (`SpotifyAuthService.cs:66`). The cookie is the authoritative copy and the frontend reads the echoed value out of the URL anyway. Returning it widens the surface for no benefit.

#### P2-25 · `CallbackPage` re-arms itself after a failed exchange

`CallbackPage.tsx:55` resets `hasExchanged.current = false` in the `.catch`. Since the effect depends on `[searchParams, checkSession, navigate]`, a re-render can re-run the exchange with an authorization code Spotify has already consumed — turning one clear error into a confusing second one.

---

### 4.3 Code quality

#### P1-26 · ~700 lines of copy-pasted controller error handling

Every action in `PlaybackController` and `PlaylistsController` repeats the identical ~30-line shape: validate token → try → catch rate limit → catch `HttpRequestException` → refresh → retry → catch rate limit again → catch `Exception` → log → 500. Thirteen near-identical copies.

This is not merely verbose — it is why P1-20 exists in thirteen places rather than one, and it is where a fix will be forgotten. Both controllers should collapse to a single generic helper on the base class:

```csharp
protected Task<IActionResult> ExecuteAsync<T>(
    Func<string, CancellationToken, Task<T>> operation,
    Func<T, IActionResult> onSuccess,
    CancellationToken cancellationToken);
```

Each action then becomes two or three lines. Better still, move token attachment and 401-retry into a `DelegatingHandler` on the typed clients and map exceptions to status codes in middleware.

#### P1-27 · Hand-rolled `JsonElement` parsing, with unguarded `GetProperty` calls

Roughly 200 lines across the two services walk raw `JsonElement` trees. Several calls use `GetProperty` (throws `KeyNotFoundException` when absent) rather than `TryGetProperty` — `ParsePlaybackState` does this for `is_playing`, `shuffle_state`, `repeat_state`, and `device.name` / `device.type` / `device.is_active` (`SpotifyPlaybackService.cs:267-297`).

Spotify omits fields in real situations: podcast episodes, ads, restricted contexts. Any of those throws inside the service, surfaces as a 500, and shows the user a generic error. Replacing this with `record` DTOs plus `JsonNamingPolicy.SnakeCaseLower` deserialisation eliminates the entire failure class and deletes most of the code.

#### P2-28 · Field naming is inconsistent with the project's own stated convention

`prompts/COPILOT_TEMPLATE.md:47` mandates PascalCase private fields with no underscore prefix, and the services follow it (`HttpClient`, `Logger`, `Options`). But `InMemorySessionManager.cs:15` declares `_cleanupTimer`, breaking the rule in the one file that departs from it. Pick the documented convention and apply it uniformly.

Separately, naming a field `HttpClient` shadows the type name `HttpClient` inside the class, which is legal but genuinely confusing to read. Worth revisiting the convention itself — but that is a deliberate project decision, not a defect, so it should be changed only intentionally.

#### P2-29 · No tests, anywhere

No test project exists. The three highest-risk pieces of logic in the codebase are all cleanly unit-testable in isolation: the playback reducer, the session/refresh lifecycle, and the progress-timer state machine. These are exactly the areas where the P0 bugs live.

#### P2-30 · No global exception handling or `ProblemDetails`

Each action hand-builds `new { Error = "…" }`. There is no exception middleware, so any unhandled exception returns a raw framework 500. Standard practice is `AddProblemDetails()` plus an `IExceptionHandler`.

#### P2-31 · No configuration validation

`SpotifyOptions` is bound but never validated. With an empty `ClientId` the app starts happily and generates a broken authorize URL; the user sees a confusing Spotify error page. Needs `.ValidateDataAnnotations().ValidateOnStart()`.

#### P2-32 · No resilience policy on the HTTP clients

Three typed clients registered with no timeout override, no retry, no circuit breaker. `AddStandardResilienceHandler()` would cover the transient Spotify failures that currently propagate straight into the session-destroying catch block of P0-18.

#### P2-33 · Client secret stored in plaintext on the Pi

`appsettings.Production.json` sits next to the binary in `~/spotify-controller/`. Acceptable for a personal LAN device, but environment variables in the systemd unit (or `EnvironmentFile=` with `chmod 600`) are strictly better and no harder to set up.

#### P2-34 · Dead code

- `frontend/src/pages/HomePage.tsx` — not routed anywhere; its own comment says it will be replaced by `PlaybackPage`, which has happened. The README's auth flow still references it.
- `ISessionManager.SessionExists` — never called.
- `GET /api/playback/devices` — implemented, wired through the service layer, never called by the frontend (see P1-10).
- `PlaybackStateResponse.RepeatState` — parsed, transported, never used.
- `PUT /api/playback/restart` — exists solely to call `SeekAsync(0)`, which the client could do directly.

#### P2-35 · Accessibility gaps in the seek bar

`ProgressBar.tsx` sets `role="slider"`, `tabIndex={0}`, and full `aria-valuemin/max/now`, but implements only `onClick` — there is no keyboard handler and no drag support. It announces itself to assistive technology as an interactive slider that cannot actually be operated by keyboard.

#### P2-36 · Empty-string body sent with `Content-Type: application/json`

`SpotifyPlaybackService.cs:224` — `new StringContent(string.Empty, Encoding.UTF8, "application/json")`. An empty string is not valid JSON. Spotify tolerates it today; it should be `"{}"` or no body at all.

---

### 4.4 Documentation defects

Verified against the actual routes:

| README claim | Reality |
| --- | --- |
| `POST /api/playback/play` | `[HttpPut("play")]` — **PUT** |
| `POST /api/playback/pause` | `[HttpPut("pause")]` — **PUT** |
| `PUT /api/playlists/{id}/play` | **Does not exist.** Actual: `PUT /api/playback/playlist` with `{ playlistId }` |
| — | Missing: `GET /api/playback/currently-playing` |
| — | Missing: `PUT /api/playback/restart` |
| — | Missing: `GET /api/playlists/{id}/image` |
| Auth flow step 7 → "authenticated HomePage" | Routes to `PlaybackPage`; `HomePage` is dead code |
| "available … at `http://<pi-ip>:5000` from other devices" | False without `ASPNETCORE_URLS` (P1-21); login is loopback-only regardless (P1-22) |
| Redirect URI guidance | Contradicts `deploy/setup-pi.sh` (P1-22) |

Also undocumented: both `deploy/setup-pi.sh` and `deploy/spotify-controller.service` hardcode the Linux user `angel` (in `User=`, `WorkingDirectory=`, `ExecStart=`, and the autostart path `/home/angel/.config/autostart`). Anyone else deploying this must edit three files, and nothing says so.

---

## 5. Priority summary

### Fix first — these are the reported bugs

| # | Finding | Area |
| --- | --- | --- |
| P0-1 | Track-end handler kills the only polling loop, permanently | Playback |
| P0-2 | No polling at all while paused, so the wedge is unrecoverable | Playback |
| P0-15 | Session cookie expires after 1 h, never renewed | Auth |
| P0-16 | Server purges sessions on *access token* expiry, discarding the refresh token | Auth |
| P0-17 | In-memory sessions — every reboot forces re-login | Auth |
| P0-18 | Any transient error destroys the session | Auth |

### Fix alongside

P1-3, P1-4, P1-5, P1-6, P1-7, P1-8, P1-9, P1-10, P1-19, P1-20, P1-21, P1-22, P1-26, P1-27

### Cleanup

P2-11 through P2-14, P2-23 through P2-25, P2-28 through P2-36

## 6. What must not change

The UI is finished and the user is happy with it. The refactor is behavioural only:

- Every Tailwind class string, layout, and component tree stays byte-identical.
- `index.css` — the `.bg-layer` swipe animation system — is untouched.
- The `AnimatedBackground` two-phase double-`requestAnimationFrame` mechanism is correct and stays as-is.
- Component props may change shape where the state layer beneath them changes, but rendered output must not.
