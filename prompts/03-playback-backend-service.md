# Feature: Spotify Playback & Playlist Backend Service

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

> **This prompt is BACKEND ONLY.** No frontend changes. The React frontend will consume these endpoints in subsequent prompts.

**Feature Name:**

```
Spotify Playback & Playlist Backend Service — All Spotify Player + Playlist API Endpoints
```

**Acceptance Criteria:**

```
Playback Control Endpoints:
- [ ] PUT  /api/playback/play         — Resume playback (on active device)
- [ ] PUT  /api/playback/pause        — Pause playback
- [ ] POST /api/playback/next         — Skip to next track
- [ ] POST /api/playback/previous     — Skip to previous track
- [ ] PUT  /api/playback/seek         — Seek to position (accepts positionMs query param)
- [ ] PUT  /api/playback/volume       — Set volume (accepts volumePercent query param)
- [ ] PUT  /api/playback/shuffle      — Toggle shuffle (reads current state, inverts it, returns new state)
- [ ] PUT  /api/playback/restart      — Restart current track (seek to 0ms)

Playback State Endpoints:
- [ ] GET  /api/playback/state        — Get full playback state (is_playing, shuffle, device, context, progress, etc.)
- [ ] GET  /api/playback/currently-playing — Get currently playing track (title, artist, album art, artist image, progress, duration)
- [ ] GET  /api/playback/devices      — Get available Spotify Connect devices

Playlist Endpoints:
- [ ] GET  /api/playlists             — Get current user's playlists (id, name, image)
- [ ] GET  /api/playlists/{id}/image  — Get playlist cover image URL
- [ ] PUT  /api/playback/playlist     — Change playback to a specific playlist (accepts playlistId in body)

Architecture:
- [ ] ISpotifyPlaybackService interface in Core with all playback methods
- [ ] ISpotifyPlaylistService interface in Core with all playlist methods
- [ ] SpotifyPlaybackService implementation in Infrastructure (typed HttpClient)
- [ ] SpotifyPlaylistService implementation in Infrastructure (typed HttpClient)
- [ ] PlaybackController in Api (thin, delegates to services)
- [ ] PlaylistController in Api (thin, delegates to services)
- [ ] All DTOs in Core/Models — typed, not raw JSON
- [ ] Session validation on all endpoints (reuse pattern from AuthController)
- [ ] Token auto-refresh when access token is near expiry (reuse ISessionManager + ISpotifyAuthService.RefreshTokenAsync)
- [ ] All endpoints return proper HTTP status codes (200, 204, 401, 500)
- [ ] Spotify 429 (rate limit) responses are caught — return 429 with Retry-After header propagated
- [ ] Both new services registered in DependencyInjection.cs
- [ ] Backend builds with zero errors and zero warnings
```

**Developer Notes:**

```
- Follow the EXACT pattern established by AuthController + SpotifyAuthService + ISpotifyAuthService.
  Scan those files first; replicate the structure precisely.
- Session handling: AuthController reads the "SpotifySession" cookie and calls ISessionManager.GetTokens().
  Do the exact same thing in PlaybackController and PlaylistController.
- Token refresh: AuthController checks token expiry and calls RefreshTokenAsync before making Spotify calls.
  Extract this into a shared helper or replicate the pattern in each service — prefer a helper
  to avoid duplicating refresh logic across 3 services.
- The old project (Rust backend) used reqwest with bearer_auth() and sent empty JSON bodies on PUT endpoints.
  Spotify's API requires Content-Length on PUTs even with no body — use the same pattern in C# HttpClient.
- For toggle_shuffle: the old project first GETs /me/player to read shuffle_state, then PUTs the inverted value.
  Keep this two-step approach.
- For fetch_current_song: the old project also fetches the artist image via GET /artists/{id}.
  Replicate this — the currently-playing endpoint returns artist ID but not artist images.
- All Spotify Player endpoints are confirmed available after Feb 2026 API changes.
- Typed HttpClients: register TWO typed clients in DI — one for SpotifyPlaybackService, one for SpotifyPlaylistService.
  Both use https://api.spotify.com as base address. The existing SpotifyAuthService already has
  its own typed client registration — follow that exact pattern.
```

**Reference Implementation (Existing Feature to Mirror):**

```
Backend auth pattern (established in prompt 01):
- Interface:      SpotifyController.Core/Interfaces/ISpotifyAuthService.cs
- Implementation: SpotifyController.Infrastructure/Services/SpotifyAuthService.cs
- Controller:     SpotifyController.Api/Controllers/AuthController.cs
- DTOs:           SpotifyController.Core/Models/SpotifyTokenResponse.cs, SpotifyUserProfile.cs
- DI:             SpotifyController.Infrastructure/DependencyInjection.cs
- Session:        SpotifyController.Core/Interfaces/ISessionManager.cs

Old project Rust backend (for Spotify API call patterns):
- src-tauri/src/main.rs — lines 55-450 cover all playback/playlist commands
  Key functions: play, pause, skip_next, skip_previous, toggle_shuffle, restart_song,
  set_volume, fetch_current_song, get_playback_state, get_devices,
  fetch_playlists, change_playlist, get_playlist_image
```

---

## Non-Negotiable Rules

### Architectural (Backend — C# .NET 8)

- **Clean Architecture layers:**
  - `SpotifyController.Api` — Controllers, middleware, Program.cs configuration
  - `SpotifyController.Core` — Interfaces, DTOs/models, service contracts, configuration models
  - `SpotifyController.Infrastructure` — Service implementations, external API clients, auth logic
- Controllers are thin — delegate to services immediately.
- Services depend on interfaces only (injected via DI). No concrete dependencies.
- HttpClient usage goes through typed clients or `IHttpClientFactory` — never `new HttpClient()`.
- Configuration flows through strongly-typed `IOptions<T>` — never raw `IConfiguration` key lookups in services.
- All public members have XML doc comments.
- Consistent **PascalCase** for all C# members regardless of scope. No underscore prefixes (e.g., `SpotifyService` not `_spotifyService`).
- `async/await` for all I/O. No `.Result` or `.Wait()`.
- Services return typed DTOs, not raw `HttpResponseMessage` or `JsonElement`.
- Use `CancellationToken` on all async controller actions and service methods.

### Session + Token Refresh Pattern (CRITICAL — Replicate Exactly)

Every protected endpoint must:

1. Read `"SpotifySession"` cookie from the request
2. Call `ISessionManager.GetTokens(sessionId)` — return 401 if null
3. Check if access token is near expiry (buffer = 60 seconds)
4. If near expiry, call `ISpotifyAuthService.RefreshTokenAsync()` and update via `ISessionManager.UpdateTokens()`
5. Use the (possibly refreshed) access token to call Spotify
6. If Spotify returns 401, attempt ONE token refresh and retry
7. If Spotify returns 429, propagate as 429 to the caller with `Retry-After` header

**Consider extracting this into a shared helper method or base controller** to avoid copy-pasting across Auth, Playback, and Playlist controllers. Propose your approach in Phase 1.

### Quality Gates

- **Get explicit approval on architecture before implementing ANY code.**
- Build after each major step — halt on errors.
- Ask when uncertain — never guess.
- Follow the existing service/controller pattern EXACTLY.

---

## Phase 1: Research & Architecture (REQUIRED — Stop for Approval)

1. **Read the existing auth implementation** — `AuthController.cs`, `SpotifyAuthService.cs`, `ISpotifyAuthService.cs`, `InMemorySessionManager.cs`, `DependencyInjection.cs`. Understand the exact session validation + token refresh pattern.
2. **Read the existing DTOs** — `SpotifyTokenResponse.cs`, `SpotifyUserProfile.cs`, etc. Note naming conventions and JSON serialization attributes.
3. **Propose architecture using this template:**

```
## Proposed Architecture

**Reference Pattern:** AuthController + SpotifyAuthService

**Backend:**
- DTOs/Models (Core/Models/):
  - PlaybackStateResponse.cs    — isPlaying, shuffleState, repeatState, progressMs, device, context
  - CurrentTrackResponse.cs     — title, artist, albumImageUrl, artistImageUrl, progressMs, durationMs, trackId
  - DeviceResponse.cs           — id, name, type, isActive, volumePercent
  - DeviceListResponse.cs       — list of DeviceResponse
  - PlaylistSummary.cs          — id, name, imageUrl
  - PlaylistListResponse.cs     — list of PlaylistSummary
  - ChangePlaylistRequest.cs    — playlistId
  - ShuffleToggleResponse.cs    — newShuffleState (bool)

- Service Interfaces (Core/Interfaces/):
  - ISpotifyPlaybackService.cs  — PlayAsync, PauseAsync, SkipNextAsync, SkipPreviousAsync,
                                   SeekAsync, SetVolumeAsync, ToggleShuffleAsync, RestartAsync,
                                   GetPlaybackStateAsync, GetCurrentlyPlayingAsync, GetDevicesAsync
  - ISpotifyPlaylistService.cs  — GetUserPlaylistsAsync, GetPlaylistImageAsync, ChangePlaylistAsync

- Service Implementations (Infrastructure/Services/):
  - SpotifyPlaybackService.cs   — typed HttpClient, implements ISpotifyPlaybackService
  - SpotifyPlaylistService.cs   — typed HttpClient, implements ISpotifyPlaylistService

- Controllers (Api/Controllers/):
  - PlaybackController.cs       — all /api/playback/* endpoints
  - PlaylistController.cs       — all /api/playlists/* endpoints

- Shared (pick one approach):
  - Option A: SpotifyControllerBase.cs — base controller with GetValidatedTokenAsync() helper
  - Option B: SpotifyTokenMiddleware — middleware that validates session + refreshes token before controller runs
  - Option C: Duplicate the pattern in each controller (not preferred)

- DI Registration:
  - DependencyInjection.cs — register both typed HttpClients + service interfaces

**Pre-Flight Checklist:**
- [ ] DTO property names match what Spotify API returns (mapped via JsonPropertyName or serializer config)
- [ ] Services depend on interfaces only (ISessionManager, ISpotifyAuthService for refresh)
- [ ] HttpClient via typed client registration (AddHttpClient<ISpotifyPlaybackService, SpotifyPlaybackService>)
- [ ] Session validation follows AuthController pattern exactly
- [ ] Token refresh is DRY (not duplicated in 3 controllers)
- [ ] 429 rate limit responses propagated with Retry-After
- [ ] No frontend changes in this prompt
```

**⛔ STOP.** Wait for approval before writing any code.

---

## Phase 2: Implementation (Iterative, Build-Verified)

**Execution order:**

### Step 1 — Core DTOs

Create all playback and playlist DTOs in `Core/Models/`. Use `JsonPropertyName` attributes where Spotify's snake_case response fields need mapping to PascalCase properties.

```
✅ Step 1 complete
   Created: [file list]
   Build: dotnet build — [pass/fail]
```

### Step 2 — Core interfaces

Create `ISpotifyPlaybackService` and `ISpotifyPlaylistService` in `Core/Interfaces/`. All methods should accept `string accessToken` and `CancellationToken`. Return typed DTOs.

```
✅ Step 2 complete
   Created: [file list]
   Build: [pass/fail]
```

### Step 3 — Shared token validation helper

Implement the session-validation + token-refresh helper. Either a base controller class, or a helper service. This avoids duplicating the cookie-reading + refresh logic in every controller.

```
✅ Step 3 complete
   Created: [file list]
   Build: [pass/fail]
   Approach chosen: [base controller / middleware / helper service]
```

### Step 4 — SpotifyPlaybackService implementation

Implement all playback methods. Each method:

1. Calls the Spotify API with bearer auth
2. Returns a typed DTO (or void for fire-and-forget commands)
3. Handles 204 (no content) from Spotify correctly
4. Does NOT handle session/token logic — that's the controller's job

Key implementation details:

- `ToggleShuffleAsync`: GET /me/player -> read shuffle_state -> PUT /me/player/shuffle?state={inverted}
- `GetCurrentlyPlayingAsync`: GET /me/player/currently-playing -> parse track, then GET /artists/{id} for artist image
- `RestartAsync`: PUT /me/player/seek?position_ms=0

```
✅ Step 4 complete
   Created: [file list]
   Build: [pass/fail]
```

### Step 5 — SpotifyPlaylistService implementation

Implement all playlist methods:

- `GetUserPlaylistsAsync`: GET /me/playlists -> map to list of PlaylistSummary
- `GetPlaylistImageAsync`: GET /playlists/{id} -> extract images[0].url
- `ChangePlaylistAsync`: PUT /me/player/play with body { context_uri: "spotify:playlist:{id}" }

```
✅ Step 5 complete
   Created: [file list]
   Build: [pass/fail]
```

### Step 6 — DI registration

Register both typed HttpClients and service interfaces in `DependencyInjection.cs`. Follow the existing `SpotifyAuthService` registration pattern exactly.

```
✅ Step 6 complete
   Modified: DependencyInjection.cs
   Build: [pass/fail]
```

### Step 7 — PlaybackController

Create `PlaybackController` with all `/api/playback/*` endpoints. Each action:

1. Validates session (via shared helper)
2. Gets valid access token (refreshed if needed)
3. Calls the service method
4. Returns appropriate status code

```
✅ Step 7 complete
   Created: PlaybackController.cs
   Build: [pass/fail]
```

### Step 8 — PlaylistController

Create `PlaylistController` with all `/api/playlists/*` endpoints. Same pattern as PlaybackController.

```
✅ Step 8 complete
   Created: PlaylistController.cs
   Build: [pass/fail]
```

### Step 9 — Manual endpoint verification

Test key endpoints using the `.http` file or curl:

- GET /api/playback/state (while Spotify is playing)
- GET /api/playback/currently-playing
- PUT /api/playback/pause -> PUT /api/playback/play
- GET /api/playlists
- All return proper JSON with typed DTO shapes

```
✅ Step 9 complete
   All endpoints responding correctly
   Build: [pass/fail]
```

---

## Phase 3: Integration & Verification

- [ ] All 14 endpoints return correct HTTP status codes
- [ ] Session validation works — 401 returned when no/invalid session cookie
- [ ] Token refresh works transparently when token is expired
- [ ] Spotify 429 responses propagated correctly with Retry-After header
- [ ] GET /api/playback/currently-playing returns artist image (secondary API call works)
- [ ] GET /api/playlists returns list with id, name, imageUrl for each playlist
- [ ] PUT /api/playback/shuffle correctly reads current state and toggles
- [ ] PUT /api/playback/restart seeks to 0ms
- [ ] All DTOs serialize to camelCase JSON (matching frontend expectations)
- [ ] Backend builds with zero errors and zero warnings
- [ ] No changes to existing AuthController, HealthController, or any frontend files
- [ ] DependencyInjection.cs cleanly registers all services

---

## C# Standards Reminder

```csharp
// Typed DTO — not JsonElement or dynamic
public class CurrentTrackResponse
{
    public string Title { get; set; }
    public string Artist { get; set; }
    public string AlbumImageUrl { get; set; }
    public string ArtistImageUrl { get; set; }
    public int ProgressMs { get; set; }
    public int DurationMs { get; set; }
}

// Service method signature — access token + cancellation token
Task<CurrentTrackResponse> GetCurrentlyPlayingAsync(string accessToken, CancellationToken cancellationToken);

// Controller — thin, delegates immediately
[HttpGet("currently-playing")]
public async Task<ActionResult<CurrentTrackResponse>> GetCurrentlyPlaying(CancellationToken cancellationToken)
{
    var accessToken = await GetValidatedTokenAsync(cancellationToken);
    if (accessToken == null) return Unauthorized();

    var track = await PlaybackService.GetCurrentlyPlayingAsync(accessToken, cancellationToken);
    if (track == null) return NoContent();
    return Ok(track);
}
```

---

## Success Criteria

This backend service layer is complete when:

- [ ] All 14 endpoints are implemented and responding
- [ ] DTOs provide typed, clean JSON responses
- [ ] Session validation is DRY (not duplicated across controllers)
- [ ] Token refresh is transparent
- [ ] Rate limiting is handled gracefully
- [ ] Build passes with zero warnings
- [ ] Ready for frontend consumption in prompt 04
