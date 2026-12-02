# P10: Authenticated API with full-text search

- **Date:** 2026-12-01
- **Milestone:** M4 Serving
- **Branch:** `p10-api` (from `main` at `728bd70`)
- **Goal:**
  - The brief's API at its **exact paths**, documented in OpenAPI and authorizable from Scalar.
  - Every endpoint is authenticated except `/health` (JWT, `admin` and `viewer` roles).
  - Weighted PostgreSQL full-text search with snippets.
- **Status:** done (PR #8)
- **Approval:** confirmed via `/save-plan` (2026-12-01)

## Context
The brief asks for an authenticated API with roles, the crawl, page, document, version, search and DLQ endpoints, and
full-text search. Until now the API has had only `/health`, `POST /crawls` and `POST /dead-letters/{taskId}/retry`, with
no authentication. ADR 0008 chose self-issued JWTs with roles and users seeded from env vars. P10 implements it, adds
the read endpoints and search, and moves the retry to the brief's path.

## Drift check (2026-12-01)
| # | Finding (docs vs code) | Effect on P10 |
|---|---|---|
| 1 | **P9 is merged (PR #7, 2026-12-01) but its docs were never closed.** The index says "in progress (pending PR)", the plan says "done (pending PR)", P9 is unticked in CLAUDE.md, and its CHANGELOG entries are still under `[Unreleased]`. The local `p9-js-rendering` branch holds the same tree under different hashes (rebased) | Step 1 closes P9: index ✅ (PR #7), CHANGELOG heading `[P9 · M3] … 2026-12-01`, CLAUDE.md tick. The stale local branch is left alone (the user's to delete) |
| 2 | ADR 0008 says admins "start **and stop** crawls", and the brief says an admin views and manages all crawls (theirs and the viewers'). No stop or list endpoint exists, and the first P10 endpoint table had neither. The groundwork is there: `CrawlJob.Cancel()` (Pending/Running → Cancelled) exists, and `ProcessCrawlTask` already skips every task of a `Cancelled` job ("job stopped") without fetching | P10 adds **`POST /crawls/{id}/cancel`** (admin) and **`GET /crawls`** (viewer, paged). Crawls are shared and have no owner; viewers stay read-only (confirmed 2026-12-01). A dated note in ADR 0008 says what admin covers: start, cancel and the DLQ |
| 3 | ADR 0008 says nothing about where users live or how passwords are hashed. The env has passwords only, no usernames | Fixed usernames `admin` and `viewer`, stored in a `users` table with PBKDF2 hashes and seeded by the migrator (decisions 1–2). Recorded in a dated note in ADR 0008 |
| 4 | `JwtBearer` is already referenced in `Scraper.Api.csproj` but unused. `Program.cs` has no `AddAuthentication`/`AddAuthorization`. `CrawlEndpoints` says "no auth yet". `/health` is already `.AllowAnonymous()` | No new runtime package. `PasswordHasher<T>` ships in the ASP.NET Core shared framework |
| 5 | The retry route takes a **task id**. `dead_letter_entries` has its own id, one per task (unique `crawl_task_id`), and the upsert resets `retried_at = NULL` when a task is dead-lettered again | `/dlq/{id}` takes the **entry id**, the id that `GET /dlq` returns. `GET /dlq` lists open entries (`retried_at IS NULL`). `RetryDeadLetter` and `ResetDeadLetterAsync` switch to the entry id |
| 6 | The old path appears in `demo-dlq.sh`, three README spots (including the task-state Mermaid diagram), CLAUDE.md, ADR 0012 and code comments (`DeadLetterReason`, `RabbitMqTopology`, `ProcessCrawlTask`, `CrawlTaskConsumerService`) | All updated. History (CHANGELOG, old plans) stays as written |
| 7 | **Every `POST /crawls` caller breaks once auth is on**: `lib.sh start_crawl` (used by most demos and the benchmark), `demo-content.sh`, `demo-live-sites.sh` and the README curls | A `lib.sh` token helper. All callers are updated **in the same commit that turns auth on**, so no commit leaves the demos broken |
| 8 | No API test project and no `Mvc.Testing` package. The Postgres-gated test support lives in `Infrastructure.Tests` | New `tests/Scraper.Api.Tests` that links `PostgresTestSupport.cs` (no copy). CI already sets `SCRAPER_TEST_POSTGRES`, so CI needs no change |
| 9 | No search support exists. Titles live on `document_versions`. Blocks are rows in `content_blocks` (TPH: lists are `text[]`, tables are jsonb). **Versions are write-once**: `ON CONFLICT DO NOTHING`, and blocks are inserted only with a new version | A vector stored on `document_versions`, computed once in the store's transaction. No trigger needed (decision 7) |
| 10 | `documents` has no `site_id` and no removed flag. Both come from `pages` (`site_id`, `removed_at`) | List and search join `pages`. Status is derived: `removed` when `removed_at` is set, `active` otherwise |
| 11 | `page_fetches` holds one row per task with `raw_html` (nullable), so a page has many fetches | `/pages/{id}/raw` returns the **latest** fetch. `rawHtml` is nullable |
| 12 | `/health` already returns `queueLength` and `activeWorkers` | No change. A test proves it stays anonymous under the fallback policy |
| 13 | `POST /crawls` answers 202 with no `Location` header | It now answers `AcceptedAtRoute` → `/crawls/{id}` |
| 14 | `.env.example` and compose already hold `JWT_SIGNING_KEY` and `SEED_*`, but the shared `x-dotnet-env` anchor also hands them to **every worker**, which never uses them | No new settings. The three secrets move out of the anchor into `api` and `migrator` only (least privilege) |
| 15 | The `save-plan` skill wasn't available when the plan was presented | It was available at approval time, and this file was written with it |

## Steps (one commit each; each one updates `docs/CHANGELOG.md`)
- [x] 1. `docs: close out P9 and add the P10 plan`
- [x] 2. `feat(auth): add users, password seeding and POST /auth/token`
- [x] 3. `feat(api): require roles on every endpoint and move the retry to /dlq/{id}/retry`
- [x] 4. `feat(crawl): list crawls, show progress and cancel a crawl`
- [x] 5. `feat(api): add raw page and DLQ list endpoints`
- [x] 6. `feat(api): add document list, detail and version history endpoints`
- [x] 7. `feat(search): add a weighted tsvector with a GIN index and GET /search`
- [x] 8. `docs: add ADR 0016, the .http walkthrough and update docs for P10`

### 1. Close out P9
- `docs/plans/README.md`: P9 ✅ done (PR #7); P10 row linking this file, 🔄 in progress.
- CHANGELOG: rename `[Unreleased]` → `[P9 · M3] JS rendering and pagination: 2026-12-01` and open a new `[Unreleased]`.
- CLAUDE.md: tick P9.
- This plan file is committed with this step.

### 2. Users and tokens
- **Domain:** `Users/User` (Id, Username, PasswordHash, Role) and `Users/UserRole { Admin, Viewer }`.
- **Migration `AddUsers`:** table `users (id uuid, username text UNIQUE, password_hash text, role text)`.
- **`UserSeeder` (Api):**
  - Runs in the **`--migrate-only` path, after `MigrateAsync`**.
  - Hashes `Seed__AdminPassword` and `Seed__ViewerPassword` with `PasswordHasher<User>` (PBKDF2-HMAC-SHA512, salted, iterated).
  - Writes `INSERT … ON CONFLICT (username) DO UPDATE SET password_hash, role`, so changing a password in `.env` takes
    effect on the next `docker compose up`.
  - An empty password stops the migrator with a clear message.
- **`TokenService`:**
  - HS256 signed with `Jwt__SigningKey`. A key under 32 bytes fails at startup with a clear message.
  - Claims: `sub`, `name`, `role`. Fixed issuer and audience `scraper-api`, 60-minute lifetime, `ClockSkew` 30 s.
- **`POST /auth/token`** `{username, password}`:
  - Success: 200 `{accessToken, tokenType: "Bearer", expiresAt, role}`.
  - Failure: 401 ProblemDetails with the **same message for an unknown user and a wrong password**. An unknown user is
    still checked against a dummy hash, so response time doesn't reveal which usernames exist.

### 3. Roles, the fallback policy, ProblemDetails, OpenAPI and scripts
- **Policies:** `viewer` = `RequireRole("viewer", "admin")`, `admin` = `RequireRole("admin")`.
- **Default deny:** `FallbackPolicy = RequireAuthenticatedUser()`, so an endpoint added without a policy is still closed.
  - `.AllowAnonymous()` only on `/health`, `/auth/token`, `/openapi/*` and `/scalar/*`. The docs stay public so Scalar
    can load the spec and a token can be pasted into it.
- **Errors:**
  - `AddProblemDetails()`, `UseExceptionHandler()`, and `UseStatusCodePages()` so empty 401/403 bodies become
    `application/problem+json`;
  - 401 responses keep `WWW-Authenticate: Bearer`.
- **OpenAPI:**
  - a document transformer adds the `Bearer` http security scheme;
  - an operation transformer adds the security requirement to every endpoint that has authorize metadata, plus 401/403
    responses;
  - endpoints get `WithTags`, `WithSummary`, `Produces<T>` and `ProducesProblem`;
  - Scalar is configured with `Bearer` as its preferred security scheme.
- **Retry move:** `POST /dead-letters/{taskId}/retry` is **removed**, and `POST /dlq/{id:guid}/retry` takes its place.
  - Responses: 202, 404 when there's no entry, 409 when the task is no longer dead-lettered.
- **Scripts:**
  - `lib.sh` gets `api_token <admin|viewer>`: it posts the password from `.env` to `/auth/token` and parses the token
    with `python3`, as the scripts already do. It also gets `api_curl`, which adds `Authorization: Bearer …`;
  - `start_crawl`, `demo-content.sh` and `demo-live-sites.sh` use them;
  - `demo-dlq.sh` finds the entry through `GET /dlq` (not SQL) and retries it with `POST /dlq/{id}/retry`.
- **Compose:** `Jwt__SigningKey` and `Seed__*` are passed to `api` and `migrator` only.
- **README:** every curl gets a token, and the state diagram's label becomes `POST /dlq/{id}/retry`.

### 4–6. Crawl, page, DLQ and document endpoints
| Endpoint | Policy | Returns | Errors |
|---|---|---|---|
| `POST /crawls` | admin | 202 + `Location: /crawls/{id}` | 400, 404 site, 503 queue |
| `GET /crawls` | viewer | paged `CrawlSummary` list: id, site, mode, status, requested/started/finished times, and the six per-status task counts. Filters: `site`, `status` (a `CrawlJobStatus`). Order: `requested_at DESC, id` | 400 bad filter or paging |
| `POST /crawls/{id}/cancel` | admin | 202 with the job's new status (`Cancelled`) | 404, 409 already `Completed`/`Failed`/`Cancelled` |
| `GET /crawls/{id}` | viewer | the job (site, mode, status, times), **counts for all six task statuses** (zeros included) plus a total, and `errors`: the 50 most recent `Failed`/`DeadLettered` tasks (URL, status, attempts, last error) plus `errorCount` | 404 |
| `GET /pages/{id}/raw` | viewer | **JSON**: page (site, URL, `removedAt`) + latest fetch (time, mode, status, headers, ETag, Last-Modified, `rawHtml`) | 404 page, 404 never fetched |
| `GET /documents` | viewer | paged `DocumentSummary` list. Filters: `site`; `status=active\|removed` (omitted = both); `from`/`to` on the current version's `captured_at` (when the content last changed; `from` inclusive, `to` exclusive). Order: `captured_at DESC, id` | 400 bad filter or paging |
| `GET /documents/{id}` | viewer | summary + `pageId`, `publishedAt`, `contentHash`, `concepts`, `siteFields` (the stored jsonb as is), ordered **blocks**, and the latest metrics snapshot | 404 |
| `GET /documents/{id}/versions` | viewer | version summaries (number, id, hash, captured, title, block count, `isCurrent`), newest first | 404 |
| `GET /dlq` | admin | paged open entries: id, taskId, jobId, site, URL, last error, attempt count, dead-lettered at; newest first | 400 paging |
| `POST /dlq/{id}/retry` | admin | 202 | 404, 409 |
| `GET /health` | public | unchanged | 503 |

- **Step 4** covers `GET /crawls`, `GET /crawls/{id}`, `POST /crawls/{id}/cancel` and the `Location` on `POST /crawls`.
  **Step 5** covers `GET /pages/{id}/raw` and `GET /dlq`. **Step 6** covers the three `/documents` endpoints.
- **Stopping a crawl (step 4):**
  - **Application:** new use case `CancelCrawl(jobId)`, registered in `AddCrawlQueue`. Results: `Cancelled`,
    `NotFound`, `AlreadyFinished(status)`.
  - **Store:** `ICrawlStore.CancelJobAsync` runs one statement: `UPDATE crawl_jobs SET status = 'Cancelled',
    finished_at = … WHERE id = … AND status IN ('Pending', 'Running') RETURNING status`. When no row comes back, a
    second read tells "not found" from "already finished". No check-then-update race.
  - **What happens to the work:**
    - tasks still in RabbitMQ are delivered as usual, and the worker's existing check marks them `Skipped` ("job
      stopped") **without fetching**. The queue drains in seconds, and `GET /crawls/{id}` shows the `Skipped` count
      growing;
    - a task already being fetched finishes; any children it enqueues are skipped the same way;
    - nothing is deleted (ADR 0010). The job keeps its tasks, pages and documents.
  - **DLQ interaction:** `POST /dlq/{id}/retry` for a task of a cancelled job answers **409 "job cancelled"**. Until
    now it would re-queue the task, and the worker would skip it at once.
  - **No restart endpoint:** a stopped crawl is restarted by starting a new one (an `Incremental` run re-visits known
    pages).
- **Crawl list counts:** one grouped query over the current page's job ids (`crawl_tasks` already has the
  `(crawl_job_id, status)` index), not one query per job.
- **Paging** (`/crawls`, `/documents`, `/search`, `/dlq`): `page` ≥ 1 (default 1) and `pageSize` 1–100 (default 20). Values
  outside those ranges get 400 ValidationProblem.
  - Response shape: `PagedResponse<T> {items, page, pageSize, total}`.
  - Every order ends with `id`, so pages are stable.
- **Queries** live in `Scraper.Api/Queries/*` and read `ScraperDbContext` directly (decision 4). Search uses raw SQL
  through `SqlQuery<T>`, the same style as the store.

### 7. Search
- **Migration `AddDocumentSearch`:**
  - EF shadow property `SearchVector` (`NpgsqlTsVector`, nullable) on `document_versions`, with
    `HasIndex(...).HasMethod("gin")`. The Domain entity stays unaware of it.
  - Two SQL functions, the **single definition** used by both the store and the backfill:
    - `document_body_text(version_id uuid) → text`: paragraphs, list items, table caption, header and cells, and
      **code**, joined in ordinal order. Code passes through `translate(text, './:=', '    ')`, so `docker.image`,
      `maven:3.9` and `kind: Pipeline` split into searchable words.
    - `document_search_vector(version_id uuid) → tsvector` =
      - `setweight(to_tsvector('english', title), 'A')`
      - `|| setweight(to_tsvector('english', headings), 'B')`
      - `|| setweight(to_tsvector('english', left(body, 1000000)), 'C')`
  - **Backfill:** `UPDATE document_versions SET search_vector = document_search_vector(id)`.
- **How the index stays up to date:**
  - **Write-once vectors.** A version's content never changes (ADR 0010), so its vector is computed exactly once.
    `PostgresCrawlStore` runs `UPDATE document_versions SET search_vector = document_search_vector(id) WHERE id = …`
    right after inserting the new version's blocks, **in the same transaction**. A committed version therefore always
    has its vector.
  - **The GIN index** is maintained by PostgreSQL on that write (its pending list is merged by autovacuum).
  - **A change of current version** only moves `documents.current_version_id`. Search joins on it, so nothing is
    recomputed.
  - **Removed pages** are filtered through `pages.removed_at` at query time.
  - Checks: a store test, and README SQL `count(*) WHERE search_vector IS NULL` = 0.
- **`GET /search?q=&site=&page=&pageSize=`:**
  1. `websearch_to_tsquery('english', q)` (quotes, `or` and `-term` work).
  2. Filters: `search_vector @@ query`, current versions only, `removed_at IS NULL`, optional site.
  3. Ranking: `ts_rank(search_vector, query, 1)` (default weights D 0.1 / C 0.2 / B 0.4 / A 1.0; normalization 1
     divides by the log of the length, so long forum threads don't win on repetition alone). Order: `rank DESC, id`.
  4. **`ts_headline` only for the rows on the requested page** (the outer query after `LIMIT`), over headings + body
     text, with `MaxFragments=2, MaxWords=30, MinWords=10`.
  5. **Snippet safety:** `StartSel`/`StopSel` are the control characters `\u0002`/`\u0003`. C# HTML-encodes the snippet
     and then turns the markers into `<mark>…</mark>`. The snippet is safe HTML (scraped `<script>` text arrives as
     text), which P11 can render as is.
  6. An empty `q` gets 400. A query of stopwords only returns 0 hits, not an error.
  - Response: `PagedResponse<SearchHit {documentId, siteId, url, title, kind, rank, snippet, changedAt}>`.
  - **No `LIKE`/`ILIKE` anywhere.** A test checks that `EXPLAIN` uses the GIN index.

### 8. Docs and the `.http` walkthrough
- **`scraper.http`** (repo root, next to `.env`), in this order: `/health` (no token) → viewer token → `POST /crawls` as
  viewer (**403**) → admin token → `POST /crawls` (202 + Location) → `GET /crawls` → `GET /crawls/{id}` →
  `GET /documents?site=jenkins-io&pageSize=5` → `GET /documents/{id}` → `/versions` → `GET /pages/{id}/raw` →
  `GET /search?q=withCredentials` → `GET /search?q="declarative pipeline" -scripted&site=jenkins-io` → `GET /dlq` →
  `POST /dlq/{id}/retry` → `POST /crawls/{id}/cancel` as viewer (**403**) → as admin (202) → again (**409**) →
  `GET /crawls/{id}` (status `Cancelled`, `Skipped` count growing).
  - Passwords via `{{$dotenv SEED_ADMIN_PASSWORD}}`, so nothing secret is committed. Tokens and ids are captured from
    earlier responses with named requests (`{{adminToken.response.body.$.accessToken}}`).
  - Checked with the VS Code REST Client (the syntax is noted at the top of the file).
- **ADR 0016 "Full-text search in PostgreSQL"** (new): the search decisions below. Dated notes in **ADR 0008** (users
  table, migrator seeding, PBKDF2, policies, fallback policy, 60 min tokens; admin = start, cancel and the DLQ; crawls
  are shared, viewers read-only) and **ADR 0012** (retry
  path renamed to `/dlq/{id}/retry`).
- **README:**
  - intro and status → P10;
  - architecture "Current as of **P10**": API box with JWT, Scalar and search;
  - ER diagram: `users`, `document_versions.search_vector`;
  - task-state diagram: retry label;
  - Manual testing "current: P10";
  - all curls take a token;
  - new **step 12 "Authenticated API and search"**: token, the 401/403 checks, each endpoint with expected output,
    search examples, the `IS NULL` vector check and the `.http` file;
  - in step 12, **stopping a crawl**: start a `testsite` `/tree` crawl, cancel it, then watch `GET /crawls/{id}` reach
    0 queued (the rest `Skipped`) while TestSite's HIT log gets no new requests for it;
  - task-state diagram: queued tasks of a cancelled job → `Skipped` ("job stopped"); job-state transition
    `Running → Cancelled: POST /crawls/{id}/cancel`;
  - a small Mermaid sequence for token → bearer → policy → query.
- **CLAUDE.md:** layout (Api endpoints, Auth, Queries; Contracts DTOs; `tests/Scraper.Api.Tests`; `scraper.http`),
  ADRs 0001–0016, and P10 ticked at close-out.
- **Plan index:** P10 ✅ at close-out. **This plan:** `## Changes` kept current during implementation.

## Tests
How to run: `dotnet test` from the repo root. Tests marked `[PostgresFact]` need `SCRAPER_TEST_POSTGRES` (CI sets it);
without it they are skipped. Only the Api project is new: `dotnet test tests/Scraper.Api.Tests`.

- **Step 2 (integration, `tests/Scraper.Api.Tests`, `WebApplicationFactory<Program>` with in-memory config, `public partial class Program`):**
  - **Tokens:** a correct password gives a token with the right role. A wrong password and an unknown user both get the
    same 401. A key under 32 bytes fails startup. A token expires.
  - **Seeder** (`[PostgresFact]`): the stored hash is not the plaintext and verifies; re-seeding with a new password
    replaces the hash; seeding is idempotent.
  - **Infrastructure `ModelTests`** (unit): users unique index.
- **Step 3 (integration, Api.Tests):**
  - **Auth × role matrix:** every endpoint plus `/auth/token` × {anonymous, viewer, admin, wrong-signature token,
    expired token}. Each later step extends the matrix with its endpoints.
    - Denied cells expect exact codes: 401 for anonymous, bad or expired tokens; 403 for a viewer on an admin endpoint;
      `application/problem+json` body; `WWW-Authenticate: Bearer`. These run **without a database**, because
      authorization runs before the handler.
    - Allowed cells expect "not 401/403" (`[PostgresFact]`).
  - **Coverage guard:** every `RouteEndpoint` in `EndpointDataSource` (except openapi/scalar) has a matrix row, so a new
    endpoint without one fails the build.
  - **OpenAPI:** the path set equals **exactly** the brief's paths plus `/auth/token`, `GET /crawls` and
    `POST /crawls/{id}/cancel` (each later step extends the expected set). A `Bearer` scheme exists. Each
    protected operation has the security requirement; `/health` and `/auth/token` don't. The old `/dead-letters/...`
    path answers 404.
  - `/health` stays anonymous under the fallback policy.
  - **Application `RetryDeadLetterTests`** (unit): updated for the entry id.
  - **Infrastructure** (`[PostgresFact]`): `ResetDeadLetterAsync` by entry id.
  - **Architecture** (unit): the existing rules plus "Contracts has no project references".
- **Step 4:**
  - **Application `CancelCrawlTests`** (unit, existing fakes): a pending or running job → `Cancelled`; unknown id →
    `NotFound`; a completed, failed or cancelled job → `AlreadyFinished`.
  - **Application `ProcessCrawlTaskTests`** (unit): a task of a cancelled job is `Skipped` with "job stopped" and the
    fetcher is never called (pins the existing behaviour the endpoint relies on).
  - **Infrastructure** (`[PostgresFact]`): `CancelJobAsync` updates only `Pending`/`Running` jobs and sets
    `finished_at`; `ResetDeadLetterAsync` refuses a task of a cancelled job.
  - **Api** (integration, `[PostgresFact]`, data written through the real `PostgresCrawlStore`):
    - `GET /crawls`: site and status filters, newest first, per-status counts per job, paging;
    - crawl progress counts include zeros, and errors are capped at 50;
    - cancel: 202 and status `Cancelled`; a second cancel → 409; unknown id → 404;
    - `POST /crawls` sets `Location`.
- **Step 5 (integration, Api.Tests, `[PostgresFact]`):**
  - raw page returns the latest fetch; 404s;
  - DLQ list shows open entries only; retry gives 202, then 409 a second time; the job reopens; retry for a task of a
    cancelled job → 409;
  - pagination for `/dlq` (see step 6).
- **Step 6 (integration, Api.Tests, `[PostgresFact]`):**
  - document filters: site, `active`/`removed`/both, from/to;
  - blocks come back in order, including table cells;
  - version history and `isCurrent`;
  - **Pagination:** defaults, `total`, a partial last page, a page past the end returns empty items, `pageSize` 0 or
    101 → 400, stable order when ranks tie.
- **Step 7:**
  - **Search ranking** (integration, Api.Tests, `[PostgresFact]`): three documents of equal length with the term in
    title, heading and body only → ranked A > B > C. Site filter. Removed documents excluded. Only the current version
    is searched (a term only in v1 is not found).
  - **Search syntax and code** (integration): `"declarative pipeline"` phrase, `-term`, `or`, a stopword-only query
    returns 0 hits, empty `q` → 400. A Jenkinsfile code block finds `withCredentials` and `docker image` (from
    `docker.image`). A YAML block finds `tekton`.
  - **Snippets** (integration, plus a unit test of the encode-then-mark helper): contain `<mark>term</mark>`; a
    `<script>` in the content comes back encoded.
  - **Index use** (integration): `EXPLAIN` of the search query with `enable_seqscan = off` shows the GIN index.
  - **Infrastructure** (`[PostgresFact]`): the store fills `search_vector` for a new version and leaves an unchanged
    one alone; the backfill function on a version written without a vector. `ModelTests` (unit): GIN index.
- **Step 8 (manual):** `scraper.http` runs top to bottom against the stack. Scalar authorizes with a token from
  `/auth/token`. `demo-dlq.sh` and the other demo scripts PASS with auth on. The README's stop-a-crawl check: no new
  TestSite requests after the cancel, and the job ends with 0 queued tasks.

## Decisions & trade-offs
1. **Users in a `users` table with PBKDF2 hashes** (`PasswordHasher<T>`, already in the framework): hashed passwords
   belong in storage, and the table is ready for more users.
2. **The migrator seeds the users**, right after the migrations: one writer per deploy, and the API host starts
   without touching the database (auth tests don't need one).
3. **Two policies** (`viewer` admits viewer and admin; `admin`) **plus a fallback policy** that requires
   authentication: the role hierarchy is explicit, and a forgotten endpoint is closed by default.
4. **Reads are queries in the Api** against `ScraperDbContext` (as `/health` already does); writes stay in the
   Application use cases.
5. **`/dlq/{id}` is the dead-letter entry id**, the id `GET /dlq` returns.
6. **Old retry path removed, no alias.**
7. **A stored `tsvector` on the write-once version row**, computed by one SQL function in the store's transaction.
8. **Weights title A > headings B > body and code C**: Jenkinsfile and YAML matches count as much as prose.
9. **`'english'` everywhere, with code punctuation turned into spaces.**
10. **Offset paging with `total`.**
11. **Raw page returned as JSON** with a `rawHtml` string.
12. **Snippets HTML-encoded, with control-character markers turned into `<mark>`.**
13. **`/openapi` and `/scalar` stay anonymous.**
14. **No new settings:** 60 min token lifetime and the usernames `admin`/`viewer` are constants. `.env.example` gets no
    new variables; its "(used from P10 on)" comment becomes: users `admin`/`viewer` are seeded by the migrator; the
    signing key must be at least 32 characters; changing a password takes effect on the next `docker compose up`.
15. **`POST /crawls` returns `Location: /crawls/{id}`** now that the progress endpoint exists.
16. **Secrets reach only `api` and `migrator`** (moved out of the shared compose anchor).
17. **Stopping a crawl = cancelling the job** (`POST /crawls/{id}/cancel`, admin). The workers' existing "job stopped"
    check drains the queued tasks as `Skipped` without fetching; nothing is deleted.
18. **Crawls are shared and have no owner.** Admins see and manage every crawl; viewers see every crawl and change
    nothing. This is how P10 reads the brief's "an admin views and manages his and the viewers' crawls" (confirmed
    2026-12-01).
19. **`GET /crawls`** (viewer, paged, site/status filters, per-status counts) so crawls can be viewed without knowing
    their ids.
20. **DLQ retry refuses tasks of cancelled jobs** (409), so a stop isn't undone task by task.

## Alternatives considered
| # | Rejected alternative | Why |
|---|---|---|
| 1 | An in-memory user list built from env at startup | The hashing would be for show, and any later user would need a table anyway |
| 2 | Seeding at API startup | Every API replica would write at boot, and the auth tests would need a database just to start the host |
| 3 | Putting both roles into an admin's token | The hierarchy would hide in token issuing, and an endpoint without a policy would be open |
| 4 | Query ports in Application with implementations in Infrastructure | Three mapping layers for read-only SELECTs with no business rules |
| 5 | Keeping the task id in `/dlq/{id}` | The list would show one id and the retry would want another |
| 6 | An alias for the old retry path | No external clients (only `demo-dlq.sh` and the README use it), and an alias doubles the auth matrix and the OpenAPI surface |
| 7 | A trigger on `content_blocks` | It fires once per block row (N recomputes per version), and the logic is hidden from the write path |
| 8 | Code at weight D | A Jenkinsfile match such as `withCredentials` would rank below a passing prose mention |
| 9 | The `simple` configuration for code | Two query parses per search, and plurals ("pipelines") would miss |
| 10 | Keyset paging | The data is a few thousand documents, and P11's page numbers need a total |
| 11 | Serving the raw page as `text/html` | Scraped HTML would run as script on the API's origin, and the fetch details would need custom headers |
| 12 | `<b>` markers straight from `ts_headline` | Scraped markup would pass through unescaped |
| 13 | Protecting `/openapi` and `/scalar` | Scalar couldn't load the spec it uses to send the token |
| 14 | `Jwt__LifetimeMinutes`, `Seed__AdminUsername` | Settings nobody asked for |
| 15 | Stopping by purging the job's messages from RabbitMQ | The work queue is shared by all jobs, so one job's messages can't be removed selectively; the skip check already exists and is idempotent |
| 16 | `DELETE /crawls/{id}` for stopping | DELETE suggests the job is removed, and jobs are never deleted (ADR 0010) |
| 17 | Per-user crawls (`crawl_jobs.requested_by`; viewers start and stop their own) | Changes the role table (viewers would write) and adds an ownership rule to every crawl endpoint; not chosen |
| 18 | Letting a DLQ retry reopen a cancelled job | A single retry would silently restart a crawl the admin stopped |

## Out of scope
- Crawl ownership: no `requested_by`, and viewers can't start or stop crawls (decision 18).
- Restarting or resuming a cancelled crawl (start a new one instead).
- Rate limiting on `/auth/token`, refresh tokens, user self-service, more users or roles.
- New settings (`.env.example` gets comment changes only).
- Concept or kind filters on `/documents` and `/search`; concepts in the search vector.
- The Blazor pages and the Web's token handling (P11).
- Deleting the stale local `p9-js-rendering` branch.

## Files touched
- **Domain:** `Users/User.cs`, `Users/UserRole.cs` (new).
- **Application:** `Crawling/CancelCrawl.cs` (new), `Crawling/RetryDeadLetter.cs`, `Crawling/ICrawlStore.cs`
  (`CancelJobAsync`; reset by entry id).
- **Infrastructure:**
  - `Persistence/ScraperDbContext.cs`;
  - `Configurations/UserConfiguration.cs` (new) and `DocumentVersionConfiguration.cs`;
  - `Stores/PostgresCrawlStore.cs` (vector update; reset by entry id, refused for cancelled jobs; `CancelJobAsync`);
  - `Crawling/CrawlerServiceCollectionExtensions.cs` (`AddCrawlQueue` registers `CancelCrawl`);
  - migrations `AddUsers` and `AddDocumentSearch`;
  - comment fixes in `Messaging/DeadLetterReason.cs`, `Messaging/RabbitMqTopology.cs` and `Crawling/ProcessCrawlTask.cs`
    (Application).
- **Worker:** a comment in `CrawlTaskConsumerService.cs`.
- **Api:**
  - `Program.cs`;
  - `Auth/{JwtSettings, TokenService, UserSeeder, AuthEndpoints, Policies}.cs`;
  - `OpenApi/BearerSecurityTransformers.cs`;
  - `CrawlEndpoints.cs`, `DlqEndpoints.cs`, `PageEndpoints.cs`, `DocumentEndpoints.cs`, `SearchEndpoints.cs`;
  - `Queries/{Crawl,Page,Document,Search,Dlq}Queries.cs`;
  - `Paging.cs`, `Snippets.cs`.
- **Contracts** (new):
  - `TokenRequest`, `TokenResponse`, `PagedResponse<T>`;
  - `CrawlSummary`, `CrawlProgressResponse`, `TaskStatusCounts`, `CrawlTaskError`, `CancelCrawlResponse`;
  - `PageRawResponse`;
  - `DocumentSummary`, `DocumentResponse`, `BlockDto` (flat, with a `type` field), `MetricsDto`, `DocumentVersionSummary`;
  - `SearchHit`, `DeadLetterResponse`.
- **Tests:** `tests/Scraper.Api.Tests/*` (new, added to the solution) and the Infrastructure and Application tests listed
  above.
- **Packages:** `Microsoft.AspNetCore.Mvc.Testing` 10.0.x (tests only) in `Directory.Packages.props`.
- **Scripts:** `lib.sh`, `demo-dlq.sh`, `demo-content.sh`, `demo-live-sites.sh` (and any other script that calls the
  API directly).
- **Config:** `docker-compose.yml` (secrets to api and migrator only) and `.env.example` (comments only).
- **Root:** `scraper.http`.
- **Docs:**
  - `docs/decisions/0016-full-text-search.md` (new);
  - dated notes in ADRs 0008 and 0012;
  - README, CLAUDE.md, `docs/plans/README.md`, CHANGELOG;
  - this plan.

## CHANGELOG, README, CLAUDE.md and plan-index updates
- **CHANGELOG:**
  - step 1 renames `[Unreleased]` → `[P9 · M3] JS rendering and pagination: 2026-12-01` and opens a new `[Unreleased]`;
  - every later step adds lines under Added / Changed / Removed (the old retry path) / Database (`users`,
    `search_vector`, GIN, functions, backfill) / Configuration (compose secrets).
- **README, CLAUDE.md, plan index:** as listed in step 8 (and step 1 for P9's close-out).

## Done criteria
- The OpenAPI path set equals the brief's paths plus `/auth/token`, `GET /crawls` and `POST /crawls/{id}/cancel`
  (tested). `/dead-letters/...` is gone.
- An admin can list, follow and cancel any crawl; a viewer can list and follow but gets 403 on start and cancel. After
  a cancel, no new requests reach the site, and the job's remaining tasks end `Skipped`.
- The auth matrix passes for every endpoint. The coverage guard is in place. Only `/health`, `/auth/token` and the docs
  are anonymous.
- Scalar shows the Bearer scheme. Authorizing with a token from `/auth/token` makes protected calls succeed (checked by
  hand, and noted in Changes).
- Passwords are stored only as PBKDF2 hashes. Secrets reach only `api` and `migrator`.
- Search:
  - ranks title > headings > body;
  - finds Jenkinsfile and YAML terms in code blocks;
  - returns safe `<mark>` snippets;
  - uses the GIN index (EXPLAIN test);
  - no `LIKE` anywhere in the code (grep in Changes);
  - after a live crawl, no version has a NULL vector.
- `demo-dlq.sh` and every other demo script PASS with auth on. `scraper.http` runs top to bottom against the stack.
- All tests pass locally (integration variables set) and in CI. Format and Release build are clean.
- ADR 0016, the ADR 0008 and 0012 notes, CHANGELOG, README (diagrams render), CLAUDE.md and the plan index are updated.

## Risks
- **Tokenizer surprises in code:** the default parser treats some strings as `host`/`file`/`url` tokens. Punctuation is
  translated to spaces for code, and tests pin the terms that matter. Snippet highlighting runs over the untranslated
  text, so a match from a dotted name may show no `<mark>`.
- **Limits of `tsvector`:** positions above 16,383 lose position information, and to_tsvector rejects values over 1 MB.
  Body text is capped at 1 M characters. The largest forum threads are well under that. A failure would show up as a
  failed task, not a silent gap.
- **Brute force on `/auth/token`:** there's no rate limit (not asked for). PBKDF2's cost slows guessing. The report
  states this.
- **Example secrets:** the `.env.example` placeholders work if copied unchanged. A key under 32 characters is rejected
  at startup; weak passwords are not.
- **Offset paging during a running crawl:** rows can shift between pages. Acceptable for a dashboard; the `id`
  tie-breaker keeps order deterministic.
- **The `.http` syntax differs between clients** (`$dotenv`, request variables). Only the VS Code REST Client is
  supported for the video.
- **A cancel isn't instant:** the task being fetched at that moment finishes (at most one request per worker), and
  queued messages still pass through the workers to be skipped, which takes queue length × a few ms. With other jobs'
  tasks in the same queue, the skips wait their turn (the shared queue's head-of-line blocking, ADR 0015).
- **Matrix "allowed" cells need Postgres:** they're skipped locally without `SCRAPER_TEST_POSTGRES`. CI always runs them.

## Changes
- **2026-12-01: plan saved** with the `save-plan` skill (confirmed via `/save-plan`). Steps are unchanged from the
  presented plan. Added for the skill's format: per-step test layers and how to run them, "Out of scope" (taken from the
  plan's drift check and decisions), and the close-out details of step 1.
- **2026-12-01: admins can stop crawls; crawls can be listed** (confirmed by the user before implementation).
  - **Why:** the brief says an admin views and manages all crawls (theirs and the viewers'), which includes stopping
    them; ADR 0008 already said so (drift #2).
  - **Added:** `POST /crawls/{id}/cancel` (admin) and `GET /crawls` (viewer, paged). The path and the list were chosen
    by the user. New use case `CancelCrawl` and store method `CancelJobAsync`. DLQ retry answers 409 for tasks of
    cancelled jobs. Decisions 17–20, alternatives 15–18, a risk, tests, README and `.http` steps.
  - **Clarified:** crawls stay shared, with no owner, and viewers stay read-only (the user's choice). Ownership is out
    of scope.
  - **Steps:** old step 4 split into step 4 (crawl list, progress, cancel) and step 5 (raw page, DLQ list). Documents,
    search and docs became steps 6, 7 and 8. No schema change: the workers already skip tasks of cancelled jobs.
- **2026-12-01: step 1, P9 closed out.**
  - P9 plan status `done (PR #7)` with a close-out entry; plan index P9 ✅ and the P10 row (🔄 in progress, linked);
    CLAUDE.md ticks P9; README status says P9 is done; CHANGELOG `Unreleased` → `[P9 · M3] JS rendering and
    pagination: 2026-12-01 (PR #7)`, with a new `Unreleased` that lists this plan.
  - Work happens on branch `p10-api` from `main` at `728bd70`.
- **2026-12-01: step 2, users, seeding and `POST /auth/token`.**
  - **As planned:** `User`/`UserRole` (Domain), `UserConfiguration` and migration `AddUsers`, `JwtSettings`,
    `TokenService`, `UserSeeder` (run by `--migrate-only` after the migrations), `AuthEndpoints`, `TokenRequest` and
    `TokenResponse`, the new test project.
  - **Added:**
    - `Auth/Roles.cs`: the claim names `admin`/`viewer` and the `UserRole` → claim mapping. One place for them; the step 3
      policies use it too.
    - `SeedPasswords` (in `UserSeeder.cs`): reads and checks both seed variables before anything is written, so a
      missing one stops the migrator with the variable's name and no half-seeded table. The seeder writes both users in
      one transaction.
    - `JwtSettings` is resolved right after `Build()` (not read from `builder.Configuration`), so a bad key fails the
      host at startup in Docker and in `WebApplicationFactory` alike.
    - `POST /auth/token` answers 400 ValidationProblem for a blank username or password, before the database is queried.
      Usernames are case-sensitive (tested).
  - **Moved forward from step 8:** the CLAUDE.md README rules require the README to be current in the same commit, so
    this step already updates the intro, the setup table, the Tests section, steps 1 and 2 (13 tables, the `users`
    entity in the ER diagram) and adds **Manual testing step 12 "users and tokens"**. Step 8 completes step 12. CLAUDE.md's
    layout lines for Domain, Contracts and Api, and the `.env.example` auth comment (decision 14), also changed here.
  - **Not in this step (as planned):** `AddAuthentication`/`AddJwtBearer`, policies and the fallback policy (step 3).
    Until then the other endpoints still answer without a token; README step 12 says so.
  - **Verified:**
    - `dotnet test` with `SCRAPER_TEST_POSTGRES` (compose Postgres): Api.Tests 19/19 (0 skipped), Domain 184,
      Application 109, Infrastructure 151 passed (28 Redis/RabbitMQ tests skipped: those variables weren't set; nothing
      in this step touches them), Browser 7 (9 skipped, no `SCRAPER_TEST_BROWSER`). `dotnet format --verify-no-changes`
      and the Release build are clean.
    - Real stack (`docker compose up -d --build migrator api`): the migrator logged `Applying migration
      '…_AddUsers'` and "Migrations applied and users seeded"; `POST /auth/token` gave the admin a token with role
      `admin` (claims decoded with the README's command), a wrong password got the 401 ProblemDetails; `users` holds two
      84-character `AQAAAAIAAYag…` hashes (v3, PBKDF2-HMAC-SHA512, 100,000 iterations).
    - **Not verified:** rendering the changed ER diagram. Running the Mermaid CLI through `npx` was blocked in this
      session. The change is one standalone entity in the same syntax as the others; check it on GitHub after the push.
    - The migrator also logs `libgssapi_krb5.so.2: cannot open shared object file` once. That's .NET probing for the
      Kerberos library, which Npgsql doesn't need here, and it has no effect. It isn't caused by this step.
- **2026-12-01: step 3, roles on every endpoint and the retry at `/dlq/{id}/retry`.**
  - **As planned:** JWT bearer with `JwtSettings.ValidationParameters()` (`MapInboundClaims = false`, so `role`/`name`
    stay as issued); `Policies` (viewer, admin, fallback = authenticated); ProblemDetails, exception handler and status
    code pages; the two OpenAPI transformers and Scalar's preferred scheme; `/openapi` and `/scalar` anonymous;
    `POST /dlq/{id:guid}/retry` by the entry id; the old route removed; `lib.sh` token helpers and every caller;
    compose secrets only for `api` and `migrator`; README curls with a token and the state diagram's label.
  - **Differences:**
    - **No comment fixes were needed:** the "dead-letters" hits in `DeadLetterReason`, `RabbitMqTopology`,
      `ProcessCrawlTask` and `CrawlTaskConsumerService` are the verb ("the broker dead-letters it"), not the path.
    - **`demo-dlq.sh` still reads the entry id with SQL** in this step (`GET /dlq` arrives in step 5, which switches it).
      It also checks that the retry without a token answers 401.
    - **The "viewer or admin" matrix theory is added in step 4,** with the first viewer endpoint: xUnit fails a theory
      whose member data is empty.
    - **The architecture check "Contracts references no other project" lives in `Scraper.Api.Tests`**
      (`ContractsTests`), because the Application test project doesn't reference Contracts.
    - The coverage guard trims a trailing slash: a group's own route (`/crawls` + `""`) reports its raw text as
      `/crawls/`, though it matches `/crawls` (the OpenAPI path is `/crawls`).
    - `/health` also gets a tag and a summary for the docs.
    - README: Everyday commands shows how to get `$TOKEN`; new Manual testing **12.2 "Roles"** (401/403 checks and
      Scalar), 12.1 is the former step 12.
  - **Verified:**
    - Api.Tests 37/37 (Postgres set), Application 109, the store and model tests 34. All green.
    - Rebuilt API on the compose stack: no token → 401 `application/problem+json` with `WWW-Authenticate: Bearer`;
      viewer on `POST /crawls` → 403 ProblemDetails; admin → handler (404 "No site …" for an unknown site); old path →
      404; `/scalar/` and `/openapi/v1.json` → 200 without a token. `docker compose config` lists the auth variables
      only for `api` and `migrator` (keys checked, values not printed).
- **2026-12-01: step 4, crawl list, progress and cancel.**
  - **As planned:** `CancelCrawl` + `CancelJobAsync` (one guarded `UPDATE … WHERE status IN ('Pending','Running')`,
    then a read to tell "not found" from "already finished"); `GET /crawls`, `GET /crawls/{id}`,
    `POST /crawls/{id}/cancel`; `AcceptedAtRoute` → `Location: /crawls/{id}`; `RetryDeadLetterResult.JobCancelled` →
    409; `PagedResponse<T>`, `CrawlSummary`, `CrawlProgressResponse`, `TaskStatusCounts`, `CrawlTaskError`,
    `CancelCrawlResponse`; `Queries/CrawlQueries` with one grouped count query per page; `PageRequest` (paging rules).
  - **Added:**
    - `EnumNames.TryParse`: status filters accept names only (case-insensitive). `Enum.TryParse` alone would accept
      "2" as a status (tested: 400).
    - **The Api tests never need RabbitMQ or Redis:** `ApiFactory` replaces the work queue, seen set and page budget
      with in-memory fakes (`Queue` shows what was published). `ClientAs(role)` and `TestData` (crawl rows via the
      domain model) keep the tests short.
    - `scripts/demo-content.sh` now cancels its forum sample with `POST /crawls/{id}/cancel` (it used an SQL update).
  - **Differences:**
    - **`CancelCrawlTests` (Application) check the pass-through only** (the time given to the store, nothing published).
      The status rules (pending/running → cancelled, finished → `AlreadyFinished`, unknown → `NotFound`) live in one
      guarded SQL update, so the real-database store tests cover them; fakes would only echo what a test told them.
    - **The `ProcessCrawlTask` test for cancelled jobs already existed** (P5); this step adds the "job stopped" reason
      assertion to it.
    - **README:** the task-state diagram already had "Skipped … the job was cancelled"; it now names the endpoint. A new
      crawl-status diagram (Running → Completed / Cancelled / Failed, and back to Running on a DLQ retry) is in 12.3.
  - **Verified:**
    - all tests green (Api 65, Application 111, Infrastructure 154 + 28 skipped Redis/RabbitMQ, Domain 184);
      format clean.
    - Live, with the rebuilt API and worker: a 585-page TestSite tree crawl cancelled after 10 s. Viewer → 403, admin →
      202 `{"status":"Cancelled"}`, again → 409 "already Cancelled". The crawl ended `Cancelled` with 48 succeeded,
      337 skipped and 0 queued; TestSite's HIT count for the tree stayed at 48 afterwards. `GET /crawls?status=bogus` →
      400 listing the valid names.
- **2026-12-01: step 5, raw page and DLQ list.**
  - **As planned:** `GET /pages/{id}/raw` (latest fetch by `fetched_at`, then id; 404 for an unknown page and for one
    never fetched, with different details) and `GET /dlq` (open entries `retried_at IS NULL`, newest first, paged, joined
    to `crawl_tasks` for the crawl id); `PageRawResponse`, `DeadLetterResponse`; `PageQueries`, `DlqQueries`;
    `demo-dlq.sh` finds the entry through `GET /dlq` (no SQL) and also checks that the retry takes it off the list.
  - **Tests:** `PageRawTests` (latest of two fetches, raw HTML including a `<script>` returned verbatim as a JSON string,
    `application/json` content type, removed page, both 404s), `DlqTests` (newest first, fields, retry → 202 then 409, the
    entry leaves the list, the published message is attempt 1, the job reopens; unknown entry 404; paging and 400).
    `TestData` gained `PageAsync` (fetches through real tasks) and `DeadLetterAsync` (through the real store).
  - **Verified:** Api.Tests 81/81. Live: `scripts/demo-dlq.sh` **PASS** (dead-lettered after 16 s, listed by `GET /dlq`,
    401 without a token, 202 as admin, then `Succeeded`, gone from the list); `GET /pages/{id}/raw` on the demo's page
    returned the fetch with its headers and HTML; a viewer on `GET /dlq` → 403.
- **2026-12-01: step 6, document list, detail and version history.**
  - **As planned:** the three endpoints, `DocumentSummary`, `DocumentResponse`, `BlockDto` (flat, with `type`),
    `MetricsDto`, `DocumentVersionSummary`; `Queries/DocumentQueries` (documents ⋈ pages ⋈ current version; status
    derived from `pages.removed_at`; `from`/`to` on the current version's `captured_at`; order `captured_at DESC, id`);
    `siteFields` read as the stored jsonb text (`site_fields::text`), because the typed converter's options are internal
    to Infrastructure.
  - **Added:** `RouteHandlerOptions.ThrowOnBadRequest = false`. In Development (which `WebApplicationFactory` uses),
    ASP.NET Core throws on a query value that doesn't parse, and the exception handler turned `from=yesterday` into a
    500; Production already answered 400. Now it's a 400 ProblemDetails everywhere (tested).
  - **Found on the way:** EF can't translate filters on a record created through its constructor in a query
    (`select new Row(…)`); `Row` became a class with `init` properties (member initialization), which EF translates.
  - **Tests (`DocumentTests`, one fixture written through the real `PostgresCrawlStore`):** order by change date;
    every filter alone and combined (8 cases); bad status, `to ≤ from`, `pageSize=101` and an unparseable date → 400;
    paging (page 2, past the end); the current version's blocks in order with heading level, table caption/header/cells,
    code language, ordered list; `siteFields.site`; the latest metrics; a removed document stays readable;
    the history `[2, 1]` with `isCurrent`, block counts and distinct hashes; both 404s.
  - **Verified:** Api.Tests 111/111; format clean. (Live documents are checked with search in step 7.)
- **2026-12-01: step 7, weighted tsvector, GIN index and `GET /search`.**
  - **As planned:** the `SearchVector` shadow property + GIN index, migration `AddDocumentSearch` with the SQL functions and
    the backfill; the store's `UPDATE … document_search_vector(id)` after the blocks, in the same transaction;
    `Queries/SearchQueries` (count query + ranked page with `ts_headline` on the page's rows only), `Snippets`
    (control-character markers → encode → `<mark>`), `SearchHit`, `GET /search`.
  - **Differences:**
    - **`document_body_text` takes a `for_index` flag.** The plan had one body function; snippets must show code as
      stored while the index splits code punctuation, so one function with a flag serves both (the vector passes
      `true`, `ts_headline` `false`). A third function, `document_heading_text`, keeps the B weight separate.
    - **The headline text also includes the title,** so a title-only match still gets a highlighted snippet.
    - **The `site` filter is passed as `''` for "all sites"**: a null parameter has no type for PostgreSQL to compare with.
    - **Measured before choosing the translate step:** `to_tsvector('english', …)` keeps `docker.image` and
      `tekton.dev/v1` as single tokens; with `.`, `/`, `:` and `=` turned into spaces they become `docker`, `imag`,
      `tekton`, `dev`, `v1` (recorded in ADR 0016). Side effect: `3.9` becomes `3` and `9`.
    - **Found on the way:** `ts_headline`'s parser drops tag-shaped tokens (`<script>`) itself, so the snippet test
      checks a bare `a < b && c` instead (it comes back as `a &lt; b &amp;&amp; c`) and that the only tags left are
      `<mark>`s.
  - **Tests:** 21 search cases in `SearchTests` (one fixture through the real store), 2 `SnippetsTests`, 2 store tests
    (vector written once with weights, including a table cell; unchanged content leaves it; the function recomputes the
    same vector), 1 model test (GIN).
  - **Verified:**
    - all tests green (Api 134, Infrastructure 157 + 28 skipped, Application 111, Domain 184); format clean.
    - Live: the migrator applied `AddDocumentSearch`; after `scripts/demo-content.sh` (PASS) 181 versions, **0 without a
      vector**. `withCredentials` → 4 hits, highlighted inside code and prose; `docker agent` → "Using Docker with
      Pipeline" first; `"declarative pipeline" -scripted` → 2; `kubernetes&site=jenkins-community` → 10 forum topics;
      `the` → 0; about 45 ms per search request. Snippets show encoded text (`&#39;`) with `<mark>`.
    - `grep -rn LIKE src/Scraper.Api src/Scraper.Infrastructure/Persistence/Stores` finds only the doc comment that
      says "No `LIKE`": no `LIKE`/`ILIKE` in any query.
- **2026-12-01: step 8, docs and close-out.**
  - **Done:** ADR 0016 (new); dated notes in ADR 0008 (implementation, what admin covers, shared crawls) and ADR 0012
    (retry path); `scraper.http` (20 requests); README intro and status (P10 done), Manual testing "current: P10",
    12.7 (the `.http` walkthrough), the documentation table; CLAUDE.md (stack sentence, layout, `scraper.http`, ADRs
    0001–0016, P10 ticked); plan index P10 ✅ (pending PR); CHANGELOG.
  - **Verified:**
    - **`scraper.http` replayed top to bottom** against the compose stack with a small script that resolves the same
      variables (`{{$dotenv}}`, `{{$timestamp}}`, named responses): 200, 200, 403, 200, 202, 200, 200, 200, 200, 200,
      200, 200, 200, 200, 202, 403, 202, 409, 200, 401, as the comments say. It wasn't clicked through in VS Code itself.
    - **Every demo script PASSes with auth on** (rebuilt images): `demo-dlq` (24 s), `demo-timeout` (54 s), `demo-429`
      (12 s), `demo-worker-kill` (37 s), `demo-versioning` (9 s), `demo-browser` (42 s), `benchmark-tree` (127 s) and the
      live `demo-content` (415 s, its forum sample stopped with `POST /crawls/{id}/cancel` → 202).
      **`demo-live-sites.sh` was not re-run** (50 minutes against the three live sites): its only change is `start()`
      using `api_curl`, the same helper `demo-content.sh` exercised.
    - **Scalar:** the served page is configured with `"preferredSecurityScheme":["Bearer"]`, and the OpenAPI document
      has the scheme and per-operation requirements (tested). Pasting a token into the Scalar UI wasn't done here (no
      browser in this session).
    - **Mermaid:** the changed diagrams (architecture, ER `users`, task states, crawl states, the request sequence)
      weren't rendered: running the Mermaid CLI through `npx` was blocked in this session. Check them on GitHub after
      the push.
  - **Done criteria:**
    - OpenAPI path set = the brief's paths + `/auth/token`, `GET /crawls`, `POST /crawls/{id}/cancel` (tested); the old
      path is gone (404, tested). ✅
    - Auth matrix for every endpoint and the coverage guard; only `/health`, `/auth/token` and the docs anonymous. ✅
    - Admin lists, follows and cancels any crawl; a viewer gets 403 on start and cancel; after a cancel no new requests
      (48 → 48 TestSite hits) and the rest `Skipped`. ✅
    - Passwords only as PBKDF2 hashes; secrets only in `api` and `migrator`. ✅
    - Search ranks title > headings > body, finds Jenkinsfile and YAML terms, safe `<mark>` snippets, GIN index (EXPLAIN
      test), no `LIKE`, 0 NULL vectors after a live crawl. ✅
    - Demo scripts PASS; `scraper.http` replayed. ✅ (with the two notes above)
    - All tests pass locally: Api 134, Infrastructure 185 (with `SCRAPER_TEST_POSTGRES`, `SCRAPER_TEST_REDIS` and
      `SCRAPER_TEST_RABBITMQ` against the compose containers), Application 111, Domain 184, Browser 7 (9 skipped: no
      `SCRAPER_TEST_BROWSER`; P10 doesn't touch the browser code). Format and Release build clean. CI runs on the first
      push of the branch.
  - **Open points for later plans:**
    - P11 (Web UI) needs a token: the Web's `HttpClient` must log in as a user (or forward the signed-in user's token).
    - No rate limit on `/auth/token` (risk accepted in this plan; the report says so).
    - `GET /crawls/{id}` lists errors, not skip reasons; robots/out-of-scope skips show only in the counts.
- **2026-12-01: flaky rate-limiter test fixed (PR #8 CI).**
  - **What happened:** the PR's `pull_request` run failed `RedisRateLimiterTests.Eight_workers_together_stay_within_the_site_rate`
    ("Smallest gap between grants was 183 ms"; the check required ≥ 190 ms). The `push` run of the same commit passed,
    and neither the limiter nor the test changed in P10.
  - **Why:** the test timestamps a grant when the awaiting task resumes. Redis spaces grants 200 ms apart, but on a busy
    runner a resume can be late, which shrinks the *observed* gap. The bucket's `ts` field can't serve as the grant time:
    the next refused call overwrites it.
  - **Fix (test only):** the assertion is now the bucket's guarantee, at most 6 grants (capacity 1 + 5 tokens/s) in any
    1-second window, plus the unchanged total of 12–16 grants in 3 s. It only fails if a resume is delayed by more than
    200 ms, or on a real burst.
  - **Verified:** 5 consecutive local runs pass; with the limiter's capacity temporarily set to 8 (a burst) the test
    fails, then the change was reverted. Format clean.
- **2026-12-02: closed out.** PR #8 was merged by rebase on 2026-12-01 (`7824509` on `main`; same tree as the branch).
  The CHANGELOG's `Unreleased` items moved to `[P10 · M4] Authenticated API and full-text search: 2026-12-01 (PR #8)`;
  the plan index marks P10 done (CLAUDE.md already ticked it).
