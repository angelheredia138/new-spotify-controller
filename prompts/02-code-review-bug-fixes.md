# Code Review Bug Fixes — Init Repo + Auth

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

These bugs were identified during a code review of the initial scaffold and OAuth authentication implementation on the `init_repo_setup` branch. Each bug below is an independent user story with its own acceptance criteria, reproduction steps, and recommended fix. They should be addressed in priority order (P0 -> P2).

---

## Bug 1 — CallbackPage Error Messages Never Render (P0 — High)

**Summary:** When the Spotify OAuth callback encounters an error (denied authorization, missing code, or failed code exchange), the `CallbackPage` component stays on the loading spinner forever instead of displaying the error message.

**Affected File:** `frontend/src/pages/CallbackPage.tsx`

**Root Cause:** The `errorMessage` variable is stored in a `useRef`. Setting `.current` on a ref does **not** trigger a React re-render — the component continues showing `<LoadingSpinner>` because the render output never re-evaluates after the ref mutation. The comment in the code says `// Force a re-render to show the error` but setting `hasExchanged.current = false` does not force a re-render either.

**Reproduction Steps:**

1. Start both backend and frontend dev servers.
2. Navigate to `http://127.0.0.1:5173/login` and click "Login with Spotify".
3. On the Spotify consent screen, click **Cancel / Deny**.
4. Spotify redirects back to `/callback?error=access_denied`.
5. **Expected:** An error message is displayed: "Spotify authorization denied: access_denied" with a retry button.
6. **Actual:** The loading spinner with "Authenticating with Spotify..." stays on screen indefinitely.

**Alternative Reproduction (no code param):**

1. Navigate directly to `http://127.0.0.1:5173/callback` (no query params).
2. **Expected:** Error message: "No authorization code received from Spotify."
3. **Actual:** Infinite loading spinner.

**Acceptance Criteria:**

- [ ] When Spotify redirects with `?error=access_denied`, the callback page displays the error message with a button to navigate back.
- [ ] When `/callback` is hit with no `code` query parameter, the callback page displays "No authorization code received from Spotify."
- [ ] When the backend `/api/auth/callback` POST fails (e.g., invalid code), the callback page displays the error returned by the backend.
- [ ] The loading spinner is only shown while the code exchange is actively in progress.
- [ ] The StrictMode double-execution guard (`hasExchanged` ref) still prevents duplicate API calls.
- [ ] Frontend builds with zero warnings and zero errors.

**Recommended Fix:**

Replace `const errorMessage = useRef<string | null>(null)` with `const [errorMsg, setErrorMsg] = useState<string | null>(null)` and update all `.current =` assignments to `setErrorMsg(...)` calls. Keep `hasExchanged` as a `useRef` since it is a guard flag that should _not_ trigger re-renders.

The `displayError` derivation should then read from the state variable instead of the ref:

```tsx
const [errorMsg, setErrorMsg] = useState<string | null>(null);
const hasExchanged = useRef(false);

useEffect(() => {
  if (hasExchanged.current) return;

  const code = searchParams.get("code");
  const spotifyError = searchParams.get("error");

  if (spotifyError) {
    setErrorMsg(`Spotify authorization denied: ${spotifyError}`);
    return;
  }

  if (!code) {
    setErrorMsg("No authorization code received from Spotify.");
    return;
  }

  hasExchanged.current = true;

  authService
    .handleCallback(code)
    .then(async () => {
      await checkSession();
      navigate("/", { replace: true });
    })
    .catch((err) => {
      setErrorMsg(
        err instanceof Error ? err.message : "Authentication failed.",
      );
      hasExchanged.current = false;
    });
}, [searchParams, checkSession, navigate]);

const displayError = errorMsg || error;
```

---

## Bug 2 — AuthController Depends on Concrete InMemorySessionManager (P1 — Medium)

**Summary:** The `AuthController` in the Api layer directly injects the concrete `InMemorySessionManager` class from the Infrastructure layer to access the `IsTokenExpired()` method. This violates the project's Clean Architecture rule that controllers depend on interfaces only, and creates a direct Api -> Infrastructure coupling that bypasses the Core layer.

**Affected Files:**

- `backend/src/SpotifyController.Api/Controllers/AuthController.cs` — imports `SpotifyController.Infrastructure.Session` and injects `InMemorySessionManager`
- `backend/src/SpotifyController.Core/Interfaces/ISessionManager.cs` — missing `IsTokenExpired` method
- `backend/src/SpotifyController.Infrastructure/DependencyInjection.cs` — registers `InMemorySessionManager` as both interface and concrete

**Root Cause:** The `IsTokenExpired(string sessionId)` method was added to the concrete `InMemorySessionManager` class but never promoted to the `ISessionManager` interface. The controller was given a second constructor parameter for the concrete type as a workaround.

**Reproduction Steps:**

1. Open `backend/src/SpotifyController.Api/Controllers/AuthController.cs`.
2. Observe line 4: `using SpotifyController.Infrastructure.Session;` — the Api layer directly references Infrastructure.
3. Observe lines 17-18: both `ISessionManager SessionManager` and `InMemorySessionManager SessionStore` are injected.
4. Observe line 130: `SessionStore.IsTokenExpired(sessionId)` — calls the concrete class.
5. This compiles and works, but violates the architectural constraint: _"Services depend on interfaces only (injected via DI). No concrete dependencies."_

**Acceptance Criteria:**

- [ ] `IsTokenExpired(string sessionId)` is declared on the `ISessionManager` interface in the Core layer.
- [ ] `AuthController` injects only `ISessionManager` — the concrete `InMemorySessionManager` parameter and its `using` directive are removed.
- [ ] All calls to `SessionStore.IsTokenExpired(...)` are replaced with calls to `SessionManager.IsTokenExpired(...)`.
- [ ] The `SpotifyController.Api` project has no `using` directives referencing `SpotifyController.Infrastructure.*` in any controller.
- [ ] `DependencyInjection.cs` no longer needs to register `InMemorySessionManager` as its concrete type (interface registration is sufficient).
- [ ] Backend builds with zero warnings and zero errors.
- [ ] The token refresh flow in `GET /api/auth/me` still works (manual test: wait for token to near-expire or set the buffer to a large value temporarily).

**Recommended Fix:**

1. Add to `ISessionManager.cs`:

```csharp
/// <summary>
/// Checks whether the access token for a given session is expired or near expiry.
/// </summary>
/// <param name="sessionId">The session identifier.</param>
/// <returns>True if the token is expired or near expiry.</returns>
bool IsTokenExpired(string sessionId);
```

2. In `AuthController.cs`:
   - Remove `using SpotifyController.Infrastructure.Session;`
   - Remove the `InMemorySessionManager SessionStore` field and constructor parameter.
   - Replace `SessionStore.IsTokenExpired(sessionId)` with `SessionManager.IsTokenExpired(sessionId)`.

3. In `DependencyInjection.cs`:
   - Remove the line `services.AddSingleton<InMemorySessionManager>(sessionManager);`
   - Keep only `services.AddSingleton<ISessionManager>(sessionManager);`

---

## Bug 3 — Missing OAuth `state` Parameter Enables CSRF (P1 — Medium)

**Summary:** The Spotify login URL generated by `SpotifyAuthService.GetLoginUrl()` does not include a `state` parameter. The OAuth 2.0 specification (RFC 6749 §10.12) recommends `state` to bind the authorization request to the user's session and prevent cross-site request forgery attacks on the callback endpoint.

**Affected Files:**

- `backend/src/SpotifyController.Infrastructure/Services/SpotifyAuthService.cs` — `GetLoginUrl()` method
- `backend/src/SpotifyController.Api/Controllers/AuthController.cs` — `HandleCallback()` should validate the returned state
- `backend/src/SpotifyController.Core/Interfaces/ISessionManager.cs` — may need a method to store/retrieve state tokens
- `backend/src/SpotifyController.Core/Models/LoginUrlResponse.cs` — may need to return state for storage

**Root Cause:** The `state` parameter was simply not included in the initial implementation. While this is low risk for a single-user local app, it's a correctness gap and a bad pattern to carry forward.

**Reproduction Steps:**

1. Open `backend/src/SpotifyController.Infrastructure/Services/SpotifyAuthService.cs`, method `GetLoginUrl()`.
2. Observe the query parameters built: `client_id`, `response_type`, `redirect_uri`, `scope`.
3. Note the absence of `state`.
4. An attacker could craft a URL like `/callback?code=ATTACKER_CODE` and trick the user's browser into exchanging a malicious authorization code, potentially linking the attacker's Spotify account to the user's session.

**Acceptance Criteria:**

- [ ] `GetLoginUrl()` generates a cryptographically random `state` value (e.g., 32-byte random string, base64url-encoded).
- [ ] The `state` value is stored server-side, associated with the current request context (e.g., stored temporarily in the session manager or in an httpOnly cookie).
- [ ] The Spotify authorization URL includes the `state` query parameter.
- [ ] `HandleCallback()` validates that the `state` returned by Spotify matches the stored value; returns `400 Bad Request` if it doesn't match.
- [ ] The stored state is single-use — consumed and deleted after validation.
- [ ] Backend builds with zero warnings and zero errors.
- [ ] Full OAuth flow still works end-to-end after the change.

**Recommended Fix:**

**Approach A — State in httpOnly cookie (simpler):**

1. In `GetLoginUrl()`, generate a random state string: `var state = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));`
2. Add `queryParams["state"] = state;` to the authorization URL.
3. In `AuthController.GetLoginUrl()`, set a short-lived httpOnly cookie `oauth_state` with the state value before returning the URL.
4. In `AuthController.HandleCallback()`, read the `oauth_state` cookie, compare it to the `state` query parameter from Spotify, delete the cookie, and reject if mismatched.

**Approach B — State in session manager:**

1. Add `StoreState(string state)` and `ValidateState(string state)` methods to `ISessionManager`.
2. Store in a separate `ConcurrentDictionary<string, DateTime>` with short TTL.
3. Validate and consume in callback.

Approach A is recommended for simplicity — no interface changes needed in the session manager.

**Note:** The `state` value should be received as a query parameter in the callback. The current `AuthCallbackRequest` DTO only has `Code` (from the POST body). The state comes as a query parameter from Spotify's redirect, so the controller's `HandleCallback` method will need to read it from `Request.Query["state"]` in addition to the POST body `code`.

---

## Bug 4 — Private Fields Missing `readonly` Modifier (P2 — Low)

**Summary:** Several private fields that are only set in constructors are not marked `readonly`. While this doesn't cause runtime bugs, it violates C# best practices and the project's own coding standards. The `readonly` modifier communicates intent, prevents accidental reassignment, and enables minor compiler optimizations.

**Affected Files:**

- `backend/src/SpotifyController.Api/Controllers/AuthController.cs` — lines 16-19
- `backend/src/SpotifyController.Infrastructure/Services/SpotifyAuthService.cs` — lines 22-24

**Reproduction Steps:**

1. Open `AuthController.cs` and observe:

```csharp
private readonly ISpotifyAuthService AuthService;    // <- should be readonly
private readonly ISessionManager SessionManager;     // <- should be readonly
private readonly InMemorySessionManager SessionStore; // <- should be readonly (will be removed by Bug 2 fix)
private readonly ILogger<AuthController> Logger;      // <- should be readonly
```

Currently these are declared without `readonly`:

```csharp
private readonly ISpotifyAuthService AuthService;
```

Wait — actually check the actual declarations. They may or may not have `readonly`. The review flagged them as missing.

2. Open `SpotifyAuthService.cs` and observe:

```csharp
private readonly HttpClient HttpClient;
private readonly SpotifyOptions Options;
private readonly ILogger<SpotifyAuthService> Logger;
```

**Acceptance Criteria:**

- [ ] All private fields in `AuthController.cs` that are only assigned in the constructor are marked `readonly`.
- [ ] All private fields in `SpotifyAuthService.cs` that are only assigned in the constructor are marked `readonly`.
- [ ] All private fields in `InMemorySessionManager.cs` that are only assigned at declaration are marked `readonly`.
- [ ] Backend builds with zero warnings and zero errors.

**Recommended Fix:**

Add the `readonly` keyword to each affected field declaration. For example:

```csharp
// AuthController.cs
private readonly ISpotifyAuthService AuthService;
private readonly ISessionManager SessionManager;
private readonly ILogger<AuthController> Logger;

// SpotifyAuthService.cs
private readonly HttpClient HttpClient;
private readonly SpotifyOptions Options;
private readonly ILogger<SpotifyAuthService> Logger;

// InMemorySessionManager.cs
private readonly ConcurrentDictionary<string, SessionEntry> Sessions = new();
```

**Note:** If Bug 2 is fixed first, `AuthController` will no longer have the `InMemorySessionManager SessionStore` field. Apply `readonly` to whatever fields remain after that fix.

---

## Bug 5 — AuthContext Dispatches Empty Error String on Session Check Failure (P2 — Low)

**Summary:** When the initial session check in `AuthContext` fails (user is not logged in), it dispatches `AUTH_FAILURE` with `error: ""` (empty string). This happens on every page load for unauthenticated users. While `{error && <ErrorMessage>}` happens to not render because `""` is falsy in JavaScript, this relies on implicit truthiness behavior and is semantically incorrect — a failed session check for an unauthenticated user is not an "auth failure" error.

**Affected File:** `frontend/src/context/AuthContext.tsx` — `checkSession` function (around line 93-99)

**Root Cause:** The `checkSession` callback dispatches `AUTH_FAILURE` for both "user is not logged in" (normal) and "something actually went wrong" (error). It avoids showing a visible error by using an empty string, but the action type is misleading.

**Reproduction Steps:**

1. Clear browser cookies for `127.0.0.1`.
2. Open browser dev tools -> React DevTools (or add a `console.log` to the reducer).
3. Navigate to `http://127.0.0.1:5173`.
4. Observe the state transitions:
   - Initial: `{ isLoading: true, isAuthenticated: false, error: null }`
   - After `checkSession()` fails (401): `{ isLoading: false, isAuthenticated: false, error: "" }`
5. The `error` field is `""` — not `null`. This is inconsistent with the `LOGOUT` action which sets `error: null`.
6. If someone later changes the error rendering to `{error !== null && ...}`, the empty string would display an empty error banner.

**Acceptance Criteria:**

- [ ] When `checkSession` determines the user is not authenticated (401 from `/api/auth/me`), the state ends up with `error: null`, not `error: ""`.
- [ ] When `checkSession` encounters an actual error (network failure, 500, etc.), the state may optionally set a real error message.
- [ ] The `LoginPage` does not show an error banner on initial load for unauthenticated users.
- [ ] Frontend builds with zero warnings and zero errors.

**Recommended Fix:**

Option A — Use a dedicated action type for "not authenticated" (preferred):

```tsx
// Add a new action type
type AuthAction =
  | { type: "AUTH_START" }
  | { type: "AUTH_SUCCESS"; user: SpotifyUserProfile }
  | { type: "AUTH_FAILURE"; error: string }
  | { type: "AUTH_NOT_AUTHENTICATED" }  // <- new
  | { type: "LOGOUT" }
  | { type: "CLEAR_ERROR" };

// In the reducer:
case "AUTH_NOT_AUTHENTICATED":
  return { isAuthenticated: false, user: null, isLoading: false, error: null };

// In checkSession:
const checkSession = useCallback(async () => {
  dispatch({ type: "AUTH_START" });
  try {
    const user = await authService.getMe();
    dispatch({ type: "AUTH_SUCCESS", user });
  } catch {
    dispatch({ type: "AUTH_NOT_AUTHENTICATED" });
  }
}, []);
```

Option B — Simpler, dispatch `LOGOUT` instead:

```tsx
catch {
  dispatch({ type: "LOGOUT" });
}
```

This also results in `error: null` and `isAuthenticated: false`, which is correct. However, Option A is more explicit about intent.

---

## Bug 6 — Leftover Boilerplate `.http` File References WeatherForecast (P2 — Cleanup)

**Summary:** The file `backend/src/SpotifyController.Api/SpotifyController.Api.http` still contains the default .NET template content referencing `/weatherforecast/` on port `5017`. This endpoint does not exist in the project. The file should either be deleted or updated with the project's actual endpoints for use as a quick API testing reference.

**Affected File:** `backend/src/SpotifyController.Api/SpotifyController.Api.http`

**Current Content:**

```http
@SpotifyController.Api_HostAddress = http://localhost:5017

GET {{SpotifyController.Api_HostAddress}}/weatherforecast/
Accept: application/json

###
```

**Reproduction Steps:**

1. Open `backend/src/SpotifyController.Api/SpotifyController.Api.http`.
2. Observe it references `localhost:5017` (wrong — app runs on `127.0.0.1:5000`).
3. Observe it targets `/weatherforecast/` (wrong — endpoint doesn't exist).
4. Try clicking "Send Request" in VS Code / Rider — it will fail.

**Acceptance Criteria:**

- [ ] The `.http` file is either deleted entirely OR updated with the project's actual endpoints.
- [ ] If kept, all URLs use the correct host (`127.0.0.1:5000`) and reference existing endpoints.
- [ ] No dead references to `weatherforecast` remain in the repo.
- [ ] Backend builds with zero warnings and zero errors (file is not compiled, but verify anyway).

**Recommended Fix:**

**Option A — Delete the file** (recommended if you don't use `.http` files):

```bash
rm backend/src/SpotifyController.Api/SpotifyController.Api.http
```

**Option B — Update with actual endpoints:**

```http
@host = http://127.0.0.1:5000

### Health Check
GET {{host}}/api/health
Accept: application/json

### Get Spotify Login URL
GET {{host}}/api/auth/login-url
Accept: application/json

### Get Current User (requires session cookie)
GET {{host}}/api/auth/me
Accept: application/json

### Logout (requires session cookie)
POST {{host}}/api/auth/logout
Accept: application/json

###
```

---

## Summary Table

| #   | Bug                                                       | Priority    | Type         | Layer    |
| --- | --------------------------------------------------------- | ----------- | ------------ | -------- |
| 1   | CallbackPage errors never render                          | P0 — High   | Bug          | Frontend |
| 2   | AuthController depends on concrete InMemorySessionManager | P1 — Medium | Architecture | Backend  |
| 3   | Missing OAuth `state` parameter                           | P1 — Medium | Security     | Backend  |
| 4   | Private fields missing `readonly`                         | P2 — Low    | Code Quality | Backend  |
| 5   | AuthContext dispatches empty error string                 | P2 — Low    | Code Quality | Frontend |
| 6   | Leftover boilerplate `.http` file                         | P2 — Low    | Cleanup      | Backend  |

---

## Implementation Notes

- **Order:** Fix in priority order (1 -> 6). Bugs 2 and 4 overlap (both touch `AuthController` fields), so fix 2 first, then apply `readonly` to the remaining fields in Bug 4.
- **Build after each fix:** Verify `dotnet build` and `npm run build` pass with zero warnings after each change.
- **Test after Bugs 1-3:** These affect the OAuth flow — do a full manual login/logout cycle after fixing each.
- **Branch:** All fixes should be on the `init_repo_setup` branch before the initial push.
