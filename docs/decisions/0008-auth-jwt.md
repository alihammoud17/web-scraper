# ADR 0008: Self-issued JWT with roles for authentication

**Status:** Accepted (implemented in P10, milestone M4 Serving; renumbered from P9 on 2026-11-29). *Updated 2026-12-01 (P10):
how it was implemented, below.*

## Context
The brief needs two roles: `admin`, who can start and stop crawls, and `viewer`, who can only read.
There are only a handful of users.

## Decision
The API issues its own JWTs (signed with `Jwt__SigningKey`) carrying a role claim. Users are seeded
at startup from environment variables (`Seed__AdminPassword`, `Seed__ViewerPassword`). Endpoints
use role-based authorization; `/health` stays anonymous.

## Rejected alternative
**Keycloak** (or another identity provider). It's realistic for production, but it's one more
container plus realm configuration, for a feature the brief covers with two roles.

## Consequences
- No extra container. The whole flow is visible in a few files.
- We own key handling: the signing key comes from the environment, never from the repo.
- No SSO, refresh-token rotation or user self-service. None of that is required.

## Implementation (2026-12-01, P10)
- **Users:** a `users` table (`username` unique, `password_hash`, `role`) with the fixed users `admin` and `viewer`. The
  **migrator** (`--migrate-only`) seeds them right after the migrations: PBKDF2 hashes from ASP.NET Core's
  `PasswordHasher` (HMAC-SHA512, 100,000 iterations, random salt), as an upsert on the username, so a password changed in
  `.env` applies on the next `docker compose up`. The API only reads the table.
- **Tokens:** `POST /auth/token` issues HS256 JWTs (issuer and audience `scraper-api`, claims `sub`, `name`, `role`,
  60 minutes, 30 s clock skew). A wrong password and an unknown user get the same 401, with the same hashing work. A
  signing key under 32 bytes stops the host at startup.
- **Roles:** policy `viewer` admits viewers and admins, policy `admin` admins only; a **fallback policy** requires a
  signed-in user, so an endpoint mapped without a policy is closed. Anonymous: `/health`, `/auth/token` and the API docs
  (`/openapi`, `/scalar`, which Scalar needs to authorize).
- **What an admin manages:** starting crawls (`POST /crawls`), **stopping** them (`POST /crawls/{id}/cancel`) and the
  dead-letter queue (`GET /dlq`, `POST /dlq/{id}/retry`). Crawls are shared and have no owner: admins manage every crawl,
  viewers see every crawl and change nothing (the brief's "an admin views and manages his and the viewers' crawls").
- **Secrets** reach only the `api` and `migrator` containers; workers never receive them.
- **Errors** are ProblemDetails, including 401/403; the OpenAPI document has a `Bearer` scheme so Scalar can authorize.

## Notes
- **2026-12-02 (P11):** the web UI never hands the JWT to the browser: its server (the BFF) keeps it in an encrypted,
  httpOnly session cookie and calls the API itself ([ADR 0017](0017-ui-nextjs.md)).
