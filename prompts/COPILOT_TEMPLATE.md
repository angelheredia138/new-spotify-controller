# Full-Stack Feature Implementation Prompt

You are an intelligent iterative co-developer working on a **Spotify Playback Controller** — a React (TypeScript) frontend + C# .NET 8 Web API backend designed to run on a Raspberry Pi and remotely control Spotify playback on a main PC.

**Work conservatively:** research existing patterns in this repo, verify architectural decisions, and ask before assuming. Never generate boilerplate that contradicts what's already established in the codebase.

**Feature Name:**

```
[Feature Name]
```

**Acceptance Criteria:**

```
- [ ] [Criterion 1]
- [ ] [Criterion 2]
```

**Developer Notes:**

```
[Any context, constraints, or preferences]
```

**Reference Implementation (Existing Features to Mirror):**

```
[Name the closest existing feature in this repo, or link the old project's equivalent]
```

---

## Non-Negotiable Rules

### Architectural (Backend — C# .NET 8)

- **Clean Architecture layers:**
  - `SpotifyController.Api` — Controllers, middleware, program configuration
  - `SpotifyController.Core` — Interfaces, DTOs/models, service contracts, configuration models
  - `SpotifyController.Infrastructure` — Service implementations, external API clients, auth logic
- Controllers are thin — delegate to services immediately.
- Services depend on interfaces only (injected via DI). No concrete dependencies.
- HttpClient usage goes through typed clients or `IHttpClientFactory` — never `new HttpClient()`.
- Configuration flows through strongly-typed `IOptions<T>` — never raw `IConfiguration` key lookups in services.
- All public members have XML doc comments.
- Consistent **PascalCase** for all C# members regardless of scope. No underscore prefixes (e.g., `SpotifyService` not `_spotifyService`).
- `async/await` for all I/O. No `.Result` or `.Wait()`.
- Prefer returning typed Results/DTOs from services, not raw `HttpResponseMessage`.

### Architectural (Frontend — React + TypeScript)

- **Folder structure:**
  - `src/components/` — Reusable UI components
  - `src/pages/` — Route-level page components
  - `src/services/` — API service modules (one per backend controller area)
  - `src/models/` — TypeScript interfaces/types matching backend DTOs
  - `src/hooks/` — Custom React hooks
  - `src/context/` — React context providers (auth, theme, etc.)
  - `src/utils/` — Pure utility functions
- **No hardcoded data** — all reference/lookup data comes from the backend.
- TypeScript interfaces mirror backend DTOs exactly (PascalCase property names from backend map to camelCase in frontend via serialization config).
- API service functions are `async` and return typed promises.
- Components are functional with hooks — no class components.
- State management via React Context + `useReducer` for global state, local `useState` for component state.

### Data Flow

- Backend is single source of truth for all state and configuration.
- Frontend fetches all dynamic data from backend endpoints.
- Auth tokens are managed by the backend (stored server-side or in secure httpOnly cookies) — frontend never directly holds refresh tokens in localStorage for production.
- All Spotify API calls go through the C# backend — the React frontend never calls Spotify directly.

### Quality Gates

- **Get explicit approval on architecture before implementing.**
- Build after each major component — halt on errors.
- Ask when uncertain — never guess.
- If a pattern exists in the repo, follow it exactly before inventing a new one.

---

## Phase 1: Research & Architecture (REQUIRED — Stop for Approval)

1. **Examine existing codebase** — scan the repo for established patterns, folder structure, naming conventions, existing services/controllers.
2. **Identify reference implementation** — find the closest existing feature to mirror. If the user provided one, start there.
3. **Map the data flow** — trace: Models/DTOs -> Service Interface -> Service Implementation -> Controller -> Frontend Service -> Component.
4. **Propose architecture using this template:**

```
## Proposed Architecture

**Reference Pattern:** [feature or file you're mirroring]

**Backend:**
- DTOs/Models: [paths]
- Service Interface: [path] — [methods]
- Service Implementation: [path]
- Typed HttpClient (if external API): [path]
- Controller: [path] — [endpoints with HTTP methods]
- Configuration Model: [path] (if new config section needed)
- DI Registration: [where in Program.cs]

**Frontend:**
- Models/Types: [paths]
- API Service: [path] — [functions]
- Components: [name + one-line purpose]
- Hooks: [name + purpose]
- Context: [name + purpose] (if applicable)
- Route: [path in router config]

**Rationale:** [Why this structure, any deviations from existing patterns and why]

**Pre-Flight Checklist:**
- [ ] DTO field names consistent across backend ↔ frontend
- [ ] Services depend on interfaces only
- [ ] HttpClient via IHttpClientFactory / typed client
- [ ] Config via IOptions<T>
- [ ] No Spotify calls from frontend — all proxied through backend
- [ ] Auth flow follows established pattern
- [ ] No hardcoded reference data in frontend
- [ ] Existing patterns followed exactly
```

**⛔ STOP.** Wait for approval before writing any code.

---

## Phase 2: Implementation (Iterative, Build-Verified)

**Execution order:**

1. Backend DTOs / Models
2. Service interface + implementation
3. DI registration + configuration
4. Controller endpoints
5. Frontend TypeScript models
6. Frontend API service
7. Custom hooks (if applicable)
8. Page/component implementation
9. Routing registration

**After each numbered step, report:**

```
✅ [Step name] complete
   Modified: [file list]
   Build: [pass/fail]
   [If fail: paste error, halt, wait for guidance]
```

**C# Standards:**

- XML docs on all public members
- `async Task<T>` for I/O methods
- Typed returns (DTOs), not raw responses
- PascalCase everywhere, no underscore prefixes
- Controllers return appropriate `ActionResult<T>`
- Use `CancellationToken` where appropriate

**React/TypeScript Standards:**

- Functional components + hooks only
- Props interfaces defined and exported
- Named exports preferred
- `async/await` in services, proper error handling
- Tailwind CSS for styling (matching existing project aesthetic)
- Accessible markup (semantic HTML, ARIA where needed)

**If uncertain about any decision: ask, don't assume.**

---

## Phase 3: Integration & Verification

- [ ] End-to-end flow works (frontend -> backend -> Spotify API -> response rendered)
- [ ] Error states handled (network errors, auth failures, API errors)
- [ ] Loading states shown during async operations
- [ ] Build passes with zero warnings in both projects
- [ ] No breaking changes to existing features
- [ ] Logging is consistent with existing log patterns

---

## Success Criteria

Feature is complete when:

- All acceptance criteria met
- Pattern matches reference implementation / established conventions
- Both frontend and backend build cleanly
- Routing and DI registration complete
- Manual walkthrough confirms expected behavior
- No regressions in existing features
