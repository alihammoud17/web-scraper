# ADR 0017: Next.js for the web UI

**Status:** Accepted (2026-12-02, P11). Supersedes [ADR 0006](0006-ui-blazor.md).

## Context
The brief asks for a web dashboard: sign in, follow crawls live, start and stop them (admins), search, and read the
stored documents with their versions. ADR 0006 chose Blazor (Interactive Server) and the template was scaffolded in P2,
but no page was built on it. By P11 the API was complete (P10): JWT roles, the brief's endpoints, an OpenAPI document. The
UI is for a few admins and viewers, not the public, and it must never expose the API's token to the browser (ADR 0008).

## Decision
A **Next.js 16 app (App Router, TypeScript, React Server Components)** in `src/Scraper.Web`, built with pnpm on Node 26
and shipped as its own container (`web`, port 8081).

- **Backend for frontend (BFF):** the browser only talks to the Next.js server. On sign-in a Server Action calls
  `POST /auth/token` and seals the JWT, username, role and expiry into one encrypted, httpOnly, `SameSite=Lax` cookie
  (iron-session, `SESSION_SECRET`). Every API call is made server-side with that token. The browser never sees it, so a
  script injected into the page couldn't steal it.
- **Mutations are Server Actions** (start, cancel, retry), protected by Next.js's same-origin check; reads are server
  components plus two GET-only `/bff/*` routes for polling.
- **Generated types:** the API's committed `openapi.json` (snapshot-tested on the .NET side) generates
  `src/lib/api/schema.d.ts` (`openapi-typescript`); calls go through `openapi-fetch`. CI regenerates and fails on a diff,
  so a contract change can't drift silently.
- **Live updates by polling** (TanStack Query, every 5 s, paused while the tab is hidden), not WebSockets or SignalR: the
  API has no push channel, and 5 s is plenty for crawl progress.
- **Rendering on the server:** code highlighting (Shiki), snippet sanitising and the session never reach the browser
  bundle (`pnpm check:bundle` enforces it); a per-request CSP nonce allows only the app's own scripts.

## Rejected alternatives
- **Blazor Web App (ADR 0006).** It keeps one language, but Interactive Server holds a SignalR circuit per tab and its
  component and testing ecosystem is far smaller. The brief leaves the framework open ("a framework of your choice"); Blazor was our own P1 choice. With
  the API finished and typed through OpenAPI, sharing C# DTOs no longer outweighs a mature UI stack.
- **A browser-only SPA (React + Vite).** The token would have to live in the browser (memory or storage), which is what
  the BFF avoids, and every page would need client-side data loading.
- **Calling the API from the browser with CORS.** Same token problem, and the API would need CORS and cookies.

## Consequences
- Two toolchains: .NET for the backend, Node/pnpm for the UI. CI has a `web` job (lint, typecheck, Vitest, build, bundle
  check, generated types) and an `e2e` job (Playwright against the compose stack).
- `Scraper.Contracts` is shared with the UI through the OpenAPI document, not by project reference (ADR 0007's note).
- The Blazor template project is gone; the architecture test no longer lists a .NET web project.
- One more secret (`SESSION_SECRET`, at least 32 characters) in `.env` and compose.

## Notes
- **2026-12-03 (P13): wording corrected.** "Rejected alternatives" said the brief prefers Blazor. It doesn't: the brief
  asks for a web UI in "a framework of your choice". Blazor was our own choice in P1 (ADR 0006). The decision and its
  reasons are unchanged; README and CLAUDE.md were corrected the same way.
