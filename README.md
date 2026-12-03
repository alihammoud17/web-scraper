# Distributed Web Scraper

A distributed crawler for **Jenkins & CI/CD automation** content, built on .NET 10. Workers share a RabbitMQ queue and
Redis state, results go into PostgreSQL, and a Next.js web UI shows them.

**Status:** Phase 1 complete (P1–P14, tag `phase-1`, 2026-12-03); Phase 2 (RAG) is next, and the video follows after it. Stateless workers consume a
RabbitMQ work queue, crawl politely (robots.txt, a rate limit shared by all workers, retries) and survive killed workers,
timeouts, 429s and failing URLs. All three sites are crawled: jenkins.io and the Jenkins community forum over plain HTTP,
Artifact Hub in a headless Chromium (Playwright, worker only). Every page is cleaned, extracted with CSS selectors,
validated and stored as a versioned document with structured blocks and shared concepts (ADRs 0013–0015); counters go to
metrics snapshots. The forum's listing pages don't count as depth, so a crawl reaches 500+ pages. The API serves the
brief's endpoints at their exact paths behind JWT roles (`admin`, `viewer`; only `/health` is public): crawls (start,
list, follow, stop), raw pages, documents and their versions, the dead-letter queue, and weighted PostgreSQL full-text
search with snippets (ADRs 0008, 0016). The web UI (Next.js, ADR 0017) signs users in through its own server, which
keeps the API token in an encrypted cookie: a live dashboard (crawls, queue, health, dead letters, start/stop for
admins), search with highlighted snippets, and document pages with highlighted code, tables, metrics and a block diff
between versions. A scaling benchmark (1, 2 and 4 workers, timed from the database, with a chart) is in
[`docs/benchmark/`](docs/benchmark/), and a sample export of 100+ cleaned documents per site with licence notices is in
[`data/sample/`](data/sample/). The report ([`docs/report/report.pdf`](docs/report/report.pdf), built from Markdown and Mermaid) and the video script
are in [`docs/report/`](docs/report/). As a bonus, an autoscaler container keeps the workers between 2 and 4 from the
work queue's length (scale out at once, scale in after a delay; ADR 0018), shown on the dashboard. Plans and milestones:
[`docs/plans/README.md`](docs/plans/README.md).

## Contents

1. [Target sites](#target-sites)
2. [Architecture](#architecture)
3. [Prerequisites](#prerequisites)
4. [Getting started](#getting-started)
5. [Services and URLs](#services-and-urls)
6. [Everyday commands](#everyday-commands)
7. [Tests](#tests)
8. [Manual testing](#manual-testing)
9. [Reproducing the results](#reproducing-the-results)
10. [Troubleshooting](#troubleshooting)
11. [Documentation](#documentation)

## Target sites

Documents are linked across the three sites by **concepts**: plugin ids and CI/CD tools (maven, docker, kubernetes, …).
The theme was GTA V until 2026-11-29; why it changed is in [`docs/compliance/sites.md`](docs/compliance/sites.md)
("Theme history") and ADR 0014.

| Site | Kind | How it's fetched |
|---|---|---|
| **jenkins.io** (`jenkins-io`) | Mostly static HTML: docs, the Pipeline steps reference, blog posts | Plain HTTP, 1 req/s |
| **Artifact Hub** (`artifacthub`) | JS-rendered single-page app: Tekton tasks and pipelines, Argo templates | Headless Chromium (Playwright), 0.2 navigations/s, search pages 1–7 seeded |
| **Jenkins community forum** (`jenkins-community`) | Discourse, paginated listings (500+ pages) and topics | Plain HTTP (crawler HTML, never the JSON API), 0.5 req/s; listings at depth 0, topics at depth 1, 600 pages |

Robots.txt rules, terms, licences, rate limits and the Phase 2 compliance gate per site are in
[`docs/compliance/sites.md`](docs/compliance/sites.md).

## Architecture

*Current as of **P14** (worker autoscaler). This diagram is updated with every plan that changes a component.*

### What runs (Docker Compose)
```mermaid
flowchart TB
    user(["You: curl or a browser"])

    subgraph front["Entry points"]
        direction LR
        web["Web UI · :8081 · Next.js<br/>session cookie (BFF),<br/>calls the API server-side"]
        api["API · :8080 · JWT roles<br/>/auth/token · /crawls · /documents ·<br/>/search · /pages · /dlq · /health"]
        migrator["migrator<br/>applies migrations, seeds<br/>the users, then exits"]
    end

    autoscaler["autoscaler · every 5 s<br/>queue length → 2..4 workers<br/>docker compose --scale"]
    sock[["Docker socket"]]

    subgraph state["Shared state"]
        direction LR
        mq[("RabbitMQ<br/>crawl.tasks · crawl.retry.* ·<br/>crawl.dead")]
        redis[("Redis<br/>rate limits · seen URLs ·<br/>budgets · robots.txt cache")]
        pg[("PostgreSQL<br/>jobs · tasks · pages · documents ·<br/>versions + search vector · blocks ·<br/>metrics · users")]
    end

    subgraph workers["Workers × N"]
        direction LR
        worker["Worker<br/>polite fetch · extract ·<br/>validate · version"]
        chromium["Headless Chromium<br/>Playwright, Browser sites only"]
        worker --- chromium
    end

    subgraph targets["Target sites"]
        direction LR
        jio["jenkins.io<br/>static · 1 req/s"]
        forum["community.jenkins.io<br/>paginated · 0.5 req/s"]
        hub["Artifact Hub<br/>JS app · 0.2 req/s"]
        testsite["TestSite (local)<br/>demos and benchmark"]
    end

    user -->|browser| web
    user --> api
    web -->|"JWT, server-side only"| api
    api -->|"1 store job + seeds"| pg
    api -->|"2 publish seeds"| mq
    migrator -->|"schema, sites, users"| pg
    api -.->|"reads: documents, search, DLQ"| pg
    mq -->|"3 deliver a task"| worker
    worker -->|"4 token · seen · budget"| redis
    worker -->|"5 fetch over HTTP"| jio
    worker -->|"5 fetch over HTTP"| forum
    chromium -->|"5 render page"| hub
    worker -.->|HTTP or browser| testsite
    worker -->|"6 one transaction"| pg
    worker -->|"7 ack, child tasks, retries"| mq
    autoscaler -.->|"queue length"| mq
    autoscaler -.->|"status, decisions"| redis
    autoscaler -->|"scale workers"| sock
    sock -.-> workers
    api -.->|"/autoscaler reads status"| redis
```
The numbers follow one crawl task: the API stores and publishes it (1–2), a worker takes it (3), gets permission from
Redis (4), fetches the page (5), writes the results (6), and queues the links it found (7).
- **Work** flows through RabbitMQ, **results** go to PostgreSQL, and **shared crawl state** lives in Redis. That's why any
  number of workers can run, and any of them can die without losing work.
- **The API never fetches pages:** it validates the request, stores the job and publishes the seeds. Only workers talk to
  the target sites, and only workers carry a browser.
- **Every API call except `/health` needs a token** from `POST /auth/token`; reads (documents, search, crawl progress)
  query PostgreSQL directly, and search uses its GIN-indexed `search_vector` (ADR 0016).
- **The autoscaler** (P14, ADR 0018) reads the work queue's ready messages every 5 s and runs
  `docker compose up -d --no-recreate --scale worker=N worker` through the mounted Docker socket. It writes its status
  and decisions to Redis, where `GET /autoscaler` and the dashboard read them. The socket is root on the host: fine for
  a local demo, not for a shared host.

### How the code is organised (.NET projects)
```mermaid
flowchart BT
    domain["Scraper.Domain<br/>entities, value objects,<br/>robots.txt rules, site config"]
    app["Scraper.Application<br/>ports, PoliteFetcher, RetryPolicy,<br/>use cases, validation, concepts"]
    infra["Scraper.Infrastructure<br/>EF Core/PostgreSQL, Redis, RabbitMQ,<br/>HTTP fetcher, extractors"]
    browser["Scraper.Infrastructure.Browser<br/>Playwright fetcher"]
    contracts["Scraper.Contracts<br/>API DTOs only"]
    apihost["Scraper.Api"]
    workerhost["Scraper.Worker"]
    autoscalerhost["Scraper.Autoscaler"]

    app --> domain
    infra --> app
    browser --> app
    apihost --> infra
    apihost --> contracts
    workerhost --> infra
    workerhost --> browser
    autoscalerhost --> infra

    webui["Scraper.Web<br/>Next.js (TypeScript), not .NET"]
    openapi[["openapi.json<br/>committed API contract"]]
    apihost -. "snapshot test" .-> openapi
    webui -. "generated types" .-> openapi
```
Arrows point to what a project depends on. **Domain and Application never reference a database, queue, browser or web
framework.** The web UI (`src/Scraper.Web`) is not a .NET project: it's a Next.js app that talks to the API over HTTP and
gets its types from the API's OpenAPI document (dotted arrows). **The brief leaves the UI framework open; P1 chose Blazor (ADR 0006), and P11 built the UI in Next.js instead**,
which keeps the API token on the server and has a far larger UI and testing ecosystem (ADR 0017 supersedes ADR 0006). Only the Worker references the browser project, which keeps Playwright out of the API image. The Autoscaler uses
Infrastructure only for Redis and RabbitMQ (no browser, no database). An
architecture test (`ArchitectureTests.cs`) enforces these rules.

## Prerequisites

- Docker with Compose v2.
- .NET SDK 10.0.302 or a later 10.0 feature band (see `global.json`), only to build and test outside Docker.

## Getting started

1. Create your settings file and replace every placeholder (`.env` is git-ignored):
   ```bash
   cp .env.example .env
   ```
   | Variable | Purpose |
   |---|---|
   | `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | Database |
   | `RABBITMQ_USER`, `RABBITMQ_PASSWORD` | Queue |
   | `JWT_SIGNING_KEY` (32+ characters), `SEED_ADMIN_PASSWORD`, `SEED_VIEWER_PASSWORD` | Auth: the migrator stores users `admin` and `viewer` with hashes of these passwords; the API signs its tokens with the key |
   | `SESSION_SECRET` (32+ characters) | Web UI: seals the session cookie that holds the API token |
   | `CRAWLER_USER_AGENT` | The bot's name plus a real contact address; every site sees it |
   | `CRAWLER_PROBE_URL` | Optional; leave empty (see [Manual testing, step 9](#9-shared-rate-limit-8-workers-one-site-budget)) |
   | `QUEUE_MAX_ATTEMPTS`, `QUEUE_RETRY_DELAYS`, `CRAWLER_ATTEMPT_TIMEOUT_SECONDS` | Optional retry tuning (defaults 5 attempts; 5 s, 30 s, 2 min, 10 min; 30 s). The demo scripts set short values themselves |
   | `AUTOSCALER_MIN_WORKERS`, `AUTOSCALER_MAX_WORKERS`, `AUTOSCALER_MESSAGES_PER_WORKER`, `AUTOSCALER_COOLDOWN_SECONDS`, `AUTOSCALER_SCALE_IN_DELAY_SECONDS` | Optional autoscaler limits (defaults 2, 4, 20 waiting tasks per worker, 30 s, 60 s; see [step 16](#16-autoscaling-on-queue-length-p14)) |

2. Start everything:
   ```bash
   docker compose up --build -d
   ```
   The one-shot `migrator` service applies the database migrations first (tables plus the seeded
   `sites` rows) and seeds the two users. `api` and `worker` start only after it exits successfully. The `autoscaler`
   then brings the workers to 2 within about 10 s.

3. Check that it's up:
   ```bash
   docker compose ps -a        # migrator: Exited (0); postgres, redis, rabbitmq: healthy; api, autoscaler, 2 × worker: Up
   curl localhost:8080/health  # {"status":"healthy",...}
   ```

## Services and URLs

| Service | URL |
|---|---|
| API health | http://localhost:8080/health |
| API reference (Scalar) | http://localhost:8080/scalar |
| OpenAPI document | http://localhost:8080/openapi/v1.json |
| Web UI (Next.js; sign in as `admin` or `viewer` with the `SEED_*_PASSWORD` from `.env`) | http://localhost:8081 |
| RabbitMQ management | http://localhost:15672 (credentials from `.env`) |
| PostgreSQL (from the host) | `localhost:5434` (database, user and password from `.env`) |
| Redis (from the host) | `localhost:6381` |
| RabbitMQ AMQP (from the host) | `localhost:5673` (credentials from `.env`) |
| Autoscaler | no port: `docker compose logs -f autoscaler`, `GET /autoscaler` or the dashboard's Autoscaling panel |
| Test site | http://localhost:8090 (inside the compose network also as `testsite-bench:8080`, `testsite-versions:8080` and `testsite-browser:8080`, aliases with their own site rows; no extra host port) |

Inside the compose network the services keep their default ports (`postgres:5432`, `redis:6379`, `rabbitmq:5672`).

## Everyday commands

```bash
docker compose logs -f autoscaler          # its scaling decisions: "Scaling worker 2 → 4: queue 137 ready, 20 per worker"
# --scale holds only while the autoscaler is stopped (otherwise it corrects the count within 5 s):
docker compose stop autoscaler && docker compose up -d --scale worker=4 worker   # pin 4 workers
docker compose up -d --no-deps autoscaler  # hand the worker count back to the autoscaler
docker compose logs -f worker              # follow the workers' logs
# Every endpoint except /health needs a token (60 minutes). For the read-only user: "viewer" and SEED_VIEWER_PASSWORD.
TOKEN=$(curl -s -X POST localhost:8080/auth/token -H 'content-type: application/json' \
     -d "{\"username\":\"admin\",\"password\":\"$(grep '^SEED_ADMIN_PASSWORD=' .env | cut -d= -f2-)\"}" \
     | python3 -c 'import sys,json; print(json.load(sys.stdin)["accessToken"])')
curl -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' \
     -d '{"siteId":"testsite","seeds":["http://testsite:8080/pages/1"]}'   # start a crawl → 202 {"jobId":…}
curl -X POST localhost:8080/dlq/<id>/retry -H "authorization: Bearer $TOKEN"   # re-queue a dead-lettered task
docker compose exec postgres psql -U scraper -d scraper   # SQL shell
docker compose down                        # stop, keep the data
docker compose down -v                     # stop and delete all data (.env stays)
```

## Tests

```bash
dotnet build
dotnet test                          # unit, model, architecture and API tests (five test projects); integration and browser tests need the variables below
dotnet format --verify-no-changes    # no output = OK

# Web UI (Node 26, pnpm 12.25.1), in src/Scraper.Web:
pnpm install && pnpm lint && pnpm typecheck && pnpm test && pnpm build
pnpm gen:api                         # regenerate src/lib/api/schema.d.ts after the API's openapi.json changed
pnpm check:bundle                    # after pnpm build: no server-only code or setting names in the browser files
pnpm exec playwright install chromium   # once, for the end-to-end tests
pnpm e2e                             # end-to-end, against a running stack (docker compose up -d); data from TestSite only
SCREENSHOTS=1 pnpm e2e screenshots   # rewrites docs/screenshots (every view, light and dark, 1440 and 390 px)
pnpm dev                             # the UI on :3000 with hot reload, against the API on :8080 (src/Scraper.Web/.env.local.example)
```
After an intended API change: `SCRAPER_UPDATE_OPENAPI=1 dotnet test --filter OpenApiSnapshot` rewrites
`src/Scraper.Api/openapi.json`, then `pnpm gen:api` regenerates the web UI's types; commit both (CI fails if either is
out of date).

Integration tests against real infrastructure are skipped unless their variable is set; CI sets all four (with
service containers, and Chromium installed for the browser tests):

| Variable | Tests | Local value (after `docker compose up -d postgres redis rabbitmq`) |
|---|---|---|
| `SCRAPER_TEST_REDIS` | rate limiter, seen set, page budget, robots.txt cache | `localhost:6381` |
| `SCRAPER_TEST_POSTGRES` | crawl store (idempotent upserts), search vectors, user seeding, and the API tests that reach a handler (every endpoint, the allowed cells of the auth matrix, search); each test class uses a throw-away database | `Host=localhost;Port=5434;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>;Database=<POSTGRES_DB>` |
| `SCRAPER_TEST_RABBITMQ` | topology, delay tiers, redelivery, delivery limit, graceful stop | `amqp://<RABBITMQ_USER>:<RABBITMQ_PASSWORD>@localhost:5673/` |
| `SCRAPER_TEST_BROWSER` | the Playwright fetcher in a real headless Chromium, against TestSite's `/js` pages served in the test process | `1`, after installing the Chromium build of this Playwright version once: `pwsh tests/Scraper.Infrastructure.Browser.Tests/bin/Debug/net10.0/playwright.ps1 install chromium` (without PowerShell: `.playwright/node/<platform>/node .playwright/package/cli.js install chromium` in that folder) |

CI (GitHub Actions) runs on pushes to `main` and on pull requests: the format check, build and all .NET tests; the web UI's
lint, typecheck, unit tests, build, bundle check and generated types; the end-to-end tests against the whole compose
stack; and the Docker image builds.

## Manual testing

These are the hands-on checks for everything built so far (current: **P14, autoscaling**). Each step says
**what it shows**, the **commands**, **what you should see**, and **why** it works that way. That way you can follow what's
happening, not just copy commands. Start with a running stack ([Getting started](#getting-started)) and the
[automated tests](#tests) passing. SQL runs in the shell from [Everyday commands](#everyday-commands)
(`docker compose exec postgres psql -U scraper -d scraper`). Scripts print one line per check and end with
`RESULT: PASS` or `RESULT: FAIL`, with what each failed check got and expected.

### How a crawl works (read this first)
```mermaid
sequenceDiagram
    autonumber
    actor You
    participant API
    participant PG as PostgreSQL
    participant MQ as RabbitMQ
    participant W as Worker
    participant R as Redis
    participant Site as Target site

    You->>API: POST /crawls {"siteId": "..."}
    API->>PG: insert crawl_job + one crawl_task per seed
    API->>MQ: publish the seed tasks (confirmed)
    API-->>You: 202 {"jobId": ...}
    MQ->>W: deliver the next task (prefetch 1)
    W->>W: in the site's scope? not an excluded path?
    W->>R: robots.txt allowed? (cached 24 h)
    W->>R: take the site's token (shared bucket, waits if needed)
    W->>Site: fetch: plain HTTP, or headless Chromium for Browser sites
    Site-->>W: HTML (rendered DOM for Browser sites)
    W->>W: extract links + content, validate, hash
    W->>R: new links not seen in this job? within the page budget?
    W->>PG: ONE transaction: fetch, links, document version or rejection, metrics, child tasks
    W->>R: mark the child URLs seen
    W->>MQ: publish the child tasks (confirmed), then ack the task
    Note over W,MQ: On failure: retry later through a crawl.retry queue, or dead-letter (step 8)
```
- **Workers are stateless.** All shared state lives in PostgreSQL (results), Redis (rate limits, seen URLs, budgets,
  robots.txt cache) and RabbitMQ (work). So you can add, kill or restart workers at any time.
- **A message is acknowledged only after its transaction commits.** If a worker dies mid-task, RabbitMQ hands the task to
  another worker, and the database writes are idempotent (`INSERT … ON CONFLICT`), so redoing them changes nothing.
- **Politeness is shared:** a site sees at most its configured rate however many workers run, because every worker takes
  its tokens from the same Redis bucket.

**Words used below:**

| Term | Meaning |
|---|---|
| site | One target (`sites` table): base URL, allowed paths, rate, depth limit, page budget, HTTP or browser |
| job / task | One crawl run (`crawl_jobs`) and one URL to fetch in it (`crawl_tasks`) |
| depth | Link hops from a seed (seeds are depth 0). A site's `max_depth` stops expansion; the forum's listing pages don't count as a hop |
| budget | A site's `max_pages`: the most pages one job may queue |
| document / version | The content of one page (`documents`) and each distinct state of it (`document_versions`), identified by a hash of its content |
| block | A piece of structured content: heading, paragraph, list, code, table (`content_blocks`). Kept for Phase 2 (RAG), never only flat text |
| metrics snapshot | Counters that change all the time (likes, views, replies, stars), stored separately and kept out of the hash |
| rejection | A page that was fetched but failed validation, stored with its reasons (`document_rejections`) |
| dead letter | A task that failed permanently or ran out of retries (`dead_letter_entries`, queue `crawl.dead`) |
| concept | A shared tag (a tool such as `docker`, or a plugin such as `plugin:git`) that links documents across the three sites |

### Checking P9 before P10
Run these in order. a–c take a few minutes; d and e crawl the real sites.

| # | What | Command | Time |
|---|---|---|---|
| a | Images current, migrations applied | `docker compose up --build -d`, then step 1 | 2–5 min |
| b | Automated tests, including the headless-browser ones | [Tests](#tests), with `SCRAPER_TEST_BROWSER=1` | 1 min |
| c | Browser fetching on the local test site | steps 11.1 and 11.2 | 1 min |
| d | Live content demo | `scripts/demo-content.sh` (step 10) | 7 min |
| e | **The three live sites: 100+ documents each, forum 500+ pages** | `scripts/demo-live-sites.sh` (step 11.3) | about 50 min |

Before d and e, look at Artifact Hub's banner for an announced maintenance window, and never run them during one.

### 1. Migrations applied
**Shows:** the database schema and the seeded sites are created by code, not by hand.
```bash
docker compose logs migrator   # "Applying migration …" up to AddUsers, then "Migrations applied and users seeded; exiting"
```
**Why:** a one-shot `migrator` container (the API run with `--migrate-only`) applies EF Core migrations before the API
and workers start. Each schema change, and each change to a site's settings, is a migration in the repository.

### 2. Inspect the database
**Shows:** the tables, their constraints, and the seven configured sites.
```sql
\dt                                   -- 13 tables + __EFMigrationsHistory
\d pages                              -- unique (site_id, url); foreign keys ... ON DELETE RESTRICT
\d document_versions                  -- unique (document_id, content_hash); a GIN index on concepts
select id, fetch_mode, requests_per_second, max_depth, max_pages, pagination_path_patterns, render_ready_selector from sites;
```
**You should see** 7 sites:

| Site | What it is |
|---|---|
| `jenkins-io` | Site A, static: 1 req/s, depth 2, 300 pages |
| `artifacthub` | Site B, JS-rendered: `Browser`, 0.2 req/s, waits for a package's star count, the not-found view or search cards |
| `jenkins-community` | Site C, the paginated forum: 0.5 req/s, depth 1, 600 pages, listing pages `{/latest,/c/}` |
| `testsite` | Local test site: 5 req/s |
| `testsite-bench` | Local benchmark profile: 200 req/s |
| `testsite-browser` | Local browser demo: `Browser`, waits for `#links a` |
| `testsite-versions` | Local versioning demo: depth 0 |

How the tables relate (key columns only; `PK` = primary key, `FK` = foreign key, `UK` = part of a unique key):
```mermaid
erDiagram
    sites ||--o{ crawl_jobs : "is crawled by"
    sites ||--o{ pages : has
    crawl_jobs ||--o{ crawl_tasks : contains
    crawl_tasks |o--o{ crawl_tasks : "discovered (child links)"
    pages |o--o{ crawl_tasks : "is fetched by"
    pages ||--o{ page_fetches : "fetch history"
    crawl_tasks ||--o| page_fetches : records
    pages ||--o{ links : "outgoing links"
    pages ||--o| documents : "content of"
    documents ||--|{ document_versions : "versions (one per content hash)"
    document_versions ||--o{ content_blocks : "structured blocks"
    documents ||--o{ metrics_snapshots : "counters over time"
    crawl_tasks ||--o{ document_rejections : "failed validation"
    crawl_tasks ||--o| dead_letter_entries : "gave up"

    sites {
        varchar id PK "e.g. jenkins-io"
        varchar fetch_mode "Http or Browser"
        numeric requests_per_second
        int max_depth
        int max_pages "page budget"
        text_array pagination_path_patterns
    }
    crawl_jobs {
        uuid id PK
        varchar site_id FK
        varchar mode "Full or Incremental"
        varchar status "Running, Completed, ..."
    }
    crawl_tasks {
        uuid id PK
        uuid crawl_job_id FK,UK
        varchar url UK
        int depth
        varchar status "Queued ... Succeeded, DeadLettered"
        int attempt_count
    }
    pages {
        uuid id PK
        varchar site_id FK,UK
        varchar url UK
        timestamptz removed_at "set, never deleted"
    }
    page_fetches {
        uuid id PK
        uuid crawl_task_id FK,UK
        varchar fetch_mode
        int status_code
    }
    links {
        uuid source_page_id FK,UK
        varchar target_url UK
    }
    documents {
        uuid id PK
        uuid page_id FK,UK
        uuid current_version_id FK
        varchar kind
    }
    document_versions {
        uuid id PK
        uuid document_id FK,UK
        char content_hash UK "SHA-256 of the content"
        int version_number
        jsonb site_fields
        text_array concepts "not hashed"
    }
    content_blocks {
        uuid document_version_id FK,UK
        int ordinal UK
        varchar block_type "content or table"
        varchar kind "Heading, Paragraph, List, Code"
    }
    metrics_snapshots {
        uuid document_id FK
        uuid crawl_task_id FK,UK
        bigint likes
        bigint views
        bigint replies
        bigint stars
    }
    document_rejections {
        uuid crawl_task_id FK,UK
        text_array reasons
    }
    dead_letter_entries {
        uuid crawl_task_id FK,UK
        text last_error
        timestamptz retried_at
    }
    users {
        uuid id PK
        varchar username UK "admin or viewer"
        varchar password_hash "PBKDF2, never the password"
        varchar role "Admin or Viewer"
    }
```

**Why:** the **unique keys are the natural identities** (a page is unique per site and URL; a version is unique per
document and content hash). That makes every write idempotent. Crawls fill `crawl_jobs`, `crawl_tasks`, `pages`,
`page_fetches` and `links`; content pages also fill `documents`, `document_versions`, `content_blocks`,
`metrics_snapshots` or `document_rejections`. `users` stands alone: the migrator writes it, and the API reads it at login.

### 3. Idempotency: the same write twice adds one row
**Shows:** writing the same thing twice is harmless, which is what makes a redelivered task safe.
```sql
insert into pages (id, site_id, url, first_seen_at)
values (gen_random_uuid(), 'testsite', 'http://testsite:8080/manual-test', now())
on conflict (site_id, url) do nothing;            -- INSERT 0 1
-- run the same statement again:                   INSERT 0 0
select count(*) from pages where url = 'http://testsite:8080/manual-test';   -- 1
```
**Why:** workers never check-then-insert (two workers could both "check" before either inserts). They insert and let
the unique key decide (ADR 0010).

### 4. Unchanged content creates no new version
**Shows:** a version is identified by its content hash, so the same content can't be stored twice.
```sql
insert into documents (id, page_id, kind, first_seen_at)
select gen_random_uuid(), id, 'Page', now() from pages where url = 'http://testsite:8080/manual-test'
on conflict do nothing;

insert into document_versions (id, document_id, version_number, content_hash, captured_at, title, site_fields)
select gen_random_uuid(), d.id, 1, repeat('a', 64), now(), 'Manual test page', '{"site":"testsite"}'
from documents d join pages p on p.id = d.page_id where p.url = 'http://testsite:8080/manual-test'
on conflict (document_id, content_hash) do nothing;   -- INSERT 0 1; run it again (even with version 2): INSERT 0 0
```
**Why:** the worker hashes the cleaned, structured content (not the raw HTML, which changes with every ad or
timestamp). Counters such as likes or stars are left out of the hash. So a re-crawl of an unchanged page adds a fetch
row but no version (ADR 0009).

### 5. Pages are marked removed, never deleted
**Shows:** history is never lost: a page that disappears is flagged, and the database refuses deletes.
```sql
update pages set removed_at = now() where url = 'http://testsite:8080/manual-test';   -- how "removed" is recorded
delete from pages where url = 'http://testsite:8080/manual-test';   -- ERROR: still referenced from table "documents"
delete from sites where id = 'testsite';                            -- ERROR: still referenced from table "crawl_jobs"
```
**Why:** every foreign key is `ON DELETE RESTRICT`, so no row with history hanging off it can disappear by accident.
A crawl that finds a page gone (404/410) sets `removed_at`; a later 200 clears it (step 10). The test page stays,
marked removed; `docker compose down -v` at the end resets everything.

### 6. Re-running the migrations is a no-op
**Shows:** migrations are safe to run on every start.
```bash
docker compose up -d migrator
docker compose logs --tail 5 migrator   # "Migrations applied", no new "Applying migration"
```

### 7. Crawl through the queue
**Shows:** the whole pipeline end to end on the local test site: job → queue → workers → database. `$TOKEN` is an
admin token ([Everyday commands](#everyday-commands)).
```bash
curl -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' \
     -d '{"siteId":"testsite","seeds":["http://testsite:8080/pages/1"]}'   # 202 {"jobId":"…","seedCount":1}
```
```sql
select depth, status, attempt_count, url from crawl_tasks where crawl_job_id = '<jobId>' order by depth;
-- pages/1 … pages/4 at depths 0–3 (the site's depth limit is 3), all Succeeded after 1 attempt
select status from crawl_jobs where id = '<jobId>';   -- Completed
```
**Where to watch:**
- `docker compose logs -f worker` prints "Processing task …", "Task … done", "will retry in …" and "dead-lettered" lines.
- `curl localhost:8080/health` shows `queueLength`, the tasks waiting.
- The RabbitMQ UI (http://localhost:15672) shows the queues: `crawl.tasks` (work), `crawl.retry.<tier>` (delayed
  retries) and `crawl.dead` (dead letters).

**Why:** `/pages/N` links to `/pages/N+1`, so each page adds one level. The crawl stops at depth 3 because `testsite`'s
`max_depth` is 3. A job is `Completed` when none of its tasks is queued or running.

### 8. Fault-tolerance demos
**Shows:** the crawl survives the failures a distributed system meets. Each script stops the autoscaler, sets up its own
workers, and at the end restores 2 workers with default settings and starts the autoscaler again.

A task's life (statuses are `crawl_tasks.status`):
```mermaid
stateDiagram-v2
    [*] --> Queued: POST /crawls (seeds) or a parent page's links
    Queued --> InProgress: a worker takes it
    InProgress --> Succeeded: fetched (200, 304, a redirect, or 404/410 = page removed)
    InProgress --> Skipped: out of scope, robots.txt disallows, or the job was cancelled (POST /crawls/{id}/cancel)
    InProgress --> Queued: retryable (timeout, 429, 5xx) and attempts left, after a delay tier (5 s, 30 s, 2 min, 10 min)
    InProgress --> DeadLettered: permanent (other 4xx, bot challenge, too large) or out of attempts (5)
    InProgress --> Queued: worker killed before ack, so RabbitMQ redelivers it
    DeadLettered --> Queued: POST /dlq/{id}/retry
    Succeeded --> [*]
    Skipped --> [*]
```
- **Inside one attempt,** the HTTP fetcher already retries quickly (up to 3 times, with backoff and `Retry-After`).
- **Only when that fails** does the task go back through the queue with a growing delay. A delay queue (`crawl.retry.5s`,
  `…30s`, …) holds the message until its TTL expires, then hands it back to `crawl.tasks`.
- **After the last attempt** the message goes to `crawl.dead`, and a `dead_letter_entries` row explains why.

| Script | What it does | You should see (RESULT: PASS) | Why |
|---|---|---|---|
| `scripts/demo-worker-kill.sh` | `docker kill`s a worker in the middle of a task, then `docker stop`s another | The killed task is redelivered (`redelivered=True`) and finished by another worker: 13/13 pages, 13 fetch rows, 0 duplicates. The stopped worker finishes and acks its task, which runs exactly once | Ack only after commit plus idempotent writes; a graceful stop finishes the current task first |
| `scripts/demo-timeout.sh` | One URL hangs twice, one always hangs (2 s timeout) | The first succeeds within one task (3 requests); the second is retried through the queue and dead-lettered after 2 attempts (8 requests), with the timeout as the reason | Quick in-process retries first, then delayed retries through the queue, then the dead-letter queue |
| `scripts/demo-429.sh` | 429 "Too Many Requests" with `Retry-After: 3`, twice | Requests about 3 s apart (e.g. 0.0, 3.0, 6.1 s), then 200; task `Succeeded` | The crawler honours the server's `Retry-After` |
| `scripts/demo-dlq.sh` | A URL that always returns 500 (retry tiers 2/4/8 s, 4 attempts), then fixed | Dead-lettered in about 15 s with `gave up after 4 attempts: HTTP 500`, listed by `GET /dlq`; after `POST /dlq/{id}/retry` (admin token; without one: 401) it succeeds and leaves the list | Failed work is parked, never lost, and can be retried by hand |
| `scripts/benchmark-tree.sh` | 4 workers crawl the 585-page TestSite tree | 585/585 tasks, 0 duplicates, about 4.8 pages/s in about 2 minutes | TestSite allows 5 req/s: the shared limit, not the worker count, sets the pace |
| `scripts/benchmark-tree.sh 1 bench` | 1 worker on `testsite-bench` (200 req/s, 50 ms simulated latency per page), after a 9-page warm-up crawl | 585/585, about 37 s = about 940 pages/min, timed from the database; last line `BENCH profile=bench workers=1 span_s=… pages_per_min=…` | A high limit, so worker throughput becomes visible |
| `scripts/benchmark-tree.sh 4 bench` | The same with 4 workers | 585/585, about 8.7 s = about 4000 pages/min: about 4.3× one worker (P12's full study: [`docs/benchmark/`](docs/benchmark/)) | Scaling out works when the site allows it |

### 9. Shared rate limit: 8 workers, one site budget
**Shows:** politeness holds under scaling. Eight workers hammer one TestSite page, yet the site sees at most 5 requests
per second.
```bash
docker compose up -d --force-recreate testsite   # fresh request log
docker compose stop autoscaler                   # pin the count (the autoscaler would bring 8 back to 4)
CRAWLER_PROBE_URL=http://testsite:8080/pages/1 docker compose up -d --scale worker=8 worker
docker compose logs -f worker | grep Probe       # each worker: "Probe Fetched status=200 ..." (Ctrl+C to stop)
tools/check-rate.sh                              # after a minute or two
```
**You should see** (numbers vary slightly):
```
max in any  1 s:     6 (allowed 6)
max in any 10 s:     49 (allowed 51)
average rate:        4.88 req/s (limit 5)
smallest gap:        0.188 s (nominal 0.200 s; a few ms of network jitter is normal)
RESULT:              PASS (all workers together stayed within the limit)
```
Then:
```bash
docker compose logs --no-log-prefix testsite | grep -c ' /robots.txt '   # at most 1: cached in Redis for 24 h
docker compose up -d --scale worker=2 worker                            # without the variable: probe off
docker compose up -d --no-deps autoscaler                               # the autoscaler takes over again
```
**Why:**
- Every request, retries and robots.txt included, first takes a token from one Redis bucket per site. A Lua script
  runs atomically inside Redis and uses Redis's clock, so workers can't overspend it (ADR 0011).
- A bucket with capacity 1 allows at most ⌊rate × W⌋ + 1 requests in any W-second window; that's what the script checks.
- TestSite logs every request with its host. The script only counts the crawler's requests to `testsite:8080`.

### 10. Content: documents, versions and rejections
**Shows:** fetched pages become structured, versioned documents.
- **Processing:** every successful page of a site with an extractor (jenkins.io, the forum, Artifact Hub, TestSite's
  editable pages) is cleaned, extracted with CSS selectors (no AI), validated and hashed, in the same transaction as the
  fetch (ADR 0013).
- **Versions:** a new hash adds a version; unchanged content adds nothing.
- **Kept out of the hash:** counters go to `metrics_snapshots`, and shared **concepts** (tools, plugins) are stored per
  version for Phase 2.
- **Rejections:** a page that fails validation is stored in `document_rejections` with its reasons.

| Script | What it does | You should see (RESULT: PASS) |
|---|---|---|
| `scripts/demo-versioning.sh` | TestSite's `/editable/<key>` on `testsite-versions`: full crawl, edit, incremental crawls, delete, restore | Version 1 → edit → version 2 (version 1 kept) → no change → 304, still 2 versions → DELETE → 410, page marked removed (document kept) → POST → removed mark cleared, version 3. About 10 s |
| `scripts/demo-content.sh` | **Live sites:** jenkins.io from the Pipeline book (1 req/s, 300 pages), the forum from its first two `/latest` pages (0.5 req/s). The forum would page on to its 600-page budget, so the demo cancels that job once 40 topics are stored | jenkins.io ≥ 20 documents with table and code blocks (201 from 300 pages on 2026-11-29); forum ≥ 40 topics with likes/replies snapshots; forum pages by depth (listing pages at 0, topics at 1); no `/u/` pages; no image URLs; rejection reasons printed. About 7 minutes |

Look at the results:
```sql
-- Documents and versions per site
select p.site_id, count(distinct d.id) as documents, count(v.id) as versions
from documents d join pages p on p.id = d.page_id join document_versions v on v.document_id = d.id group by 1;

-- One page as structured blocks: headings, paragraphs, code and data tables, in order
select b.ordinal, b.block_type, b.kind, coalesce(b.text, b.caption) as text_or_caption
from document_versions v join content_blocks b on b.document_version_id = v.id
where v.title = 'Pipeline Syntax' order by b.ordinal;

-- Site-specific fields (typed per site, stored as jsonb): category, tags, author handle, accepted answer
select v.title, v.site_fields from document_versions v where v.site_fields->>'site' = 'jenkins-community' limit 3;

-- Counters, outside the hash
select likes, views, replies, stars, captured_at from metrics_snapshots order by captured_at desc limit 5;

-- Concepts link documents across sites: which documents mention kubernetes or the git plugin?
select v.title, v.concepts from document_versions v where v.concepts && array['kubernetes', 'plugin:git'] limit 5;

-- Rejection reasons: after a site redesign, a broken selector shows up here as a jump in one reason
select r.reason, count(*) from document_rejections, unnest(reasons) r(reason) group by 1 order by 2 desc;
```
**Full vs incremental crawls** (`"mode"` in `POST /crawls`):
- **Full** (the default) starts at the seeds and follows links up to the depth limit.
- **Incremental** also re-checks **every known page** of the site, each with `If-None-Match` / `If-Modified-Since`.
  - A 304 "not modified" costs the site almost nothing.
  - A 404/410 marks the page removed.
  - A later 200 clears the mark.
- Only an incremental crawl can notice that a page disappeared.
```bash
curl -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' -d '{"siteId":"jenkins-io","mode":"Incremental"}'
```

### 11. JS rendering (Artifact Hub) and 500+ pages (forum)
**Shows:** the two P9 requirements: a JavaScript-rendered site and a paginated site crawled to 500+ pages.
- **Browser sites** (`fetch_mode = 'Browser'`: `artifacthub` and the local `testsite-browser`) are loaded in a headless
  Chromium inside the worker, and the **rendered** page is processed (ADR 0015). Plain HTTP would get an empty app
  shell.
  - **Rate:** one rate-limit token per page load.
  - **Blocked:** images, fonts and media.
  - **robots.txt** still goes over plain HTTP.
  - **Waiting:** the worker waits for a site-specific "page is ready" selector, never for "network idle", which some
    pages never reach.
  - **Bot challenges** (Cloudflare "Just a moment…", captchas) are dead-lettered and never bypassed.
- **The forum's listing pages** (`/latest?page=N`, category pages `/c/…`) don't count as depth. They stay at depth 0,
  and the topics they list are depth 1. So the crawl can page through many listings without following
  topic → topic links deeper and deeper.

How the forum's depth works (`max_depth` 1, listing patterns `/latest` and `/c/`):
```mermaid
flowchart LR
    seed["/latest<br/>depth 0 (seed)"] -->|"next page: listing → listing,<br/>same depth"| p2["/latest?page=2<br/>depth 0"]
    p2 -->|same depth| p3["/latest?page=3 …<br/>depth 0"]
    seed -->|"category link,<br/>same depth"| cat["/c/using-jenkins/7<br/>depth 0"]
    seed -->|"topic: +1"| t1["/t/…/37561<br/>depth 1"]
    p2 -->|"+1"| t2["/t/…/37742<br/>depth 1"]
    cat -->|"+1"| t3["/t/…<br/>depth 1"]
    t1 -.->|"links on a topic: depth 2 > max_depth,<br/>not followed"| x["related topics, /latest …"]
```
Paging stops at the site's page budget (600), not at a depth.

How a Browser site's page is fetched:
```mermaid
flowchart LR
    task["task for a<br/>Browser site"] --> checks["scope + robots.txt<br/>(robots over plain HTTP)"]
    checks --> token["take 1 token<br/>(per page load)"]
    token --> load["Chromium: open page,<br/>wait for DOMContentLoaded"]
    load --> ready{"ready selector<br/>appears in time?"}
    ready -->|yes| challenge{"bot challenge?"}
    ready -->|no| timeout["TimeoutException<br/>→ retry later"]
    challenge -->|no| redirect{"URL changed?"}
    challenge -->|yes| dead["BotChallengeException<br/>→ dead letter, host refused"]
    redirect -->|yes| report["report redirect<br/>(target re-checked)"]
    redirect -->|no| html["rendered HTML<br/>→ same extract/validate path as HTTP"]
```
Images, fonts and media are blocked by the browser context. One Chromium per worker is started on its first Browser
task and reused.

#### 11.1 By hand: a page whose links only exist after JavaScript runs
```bash
curl -s localhost:8090/js/1 | grep -c 'href="/js/'      # 0: TestSite's raw HTML has no links
curl -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' -d '{"siteId":"testsite-browser"}'   # 202 {"jobId":"…","seedCount":1}
```
After a few seconds:
```sql
select t.depth, t.url, t.status, f.fetch_mode from crawl_tasks t join page_fetches f on f.crawl_task_id = t.id
where t.crawl_job_id = '<jobId>' order by t.depth, t.url;
-- 5 rows, all Succeeded and Browser: /js/1 (depth 0), /js/2 and /js/3 (depth 1), /js/4 and /js/5 (depth 2)
```
```bash
docker compose logs --no-log-prefix testsite | grep testsite-browser | grep -c pixel.png   # 0: images are blocked
```
**Why:** each `/js/N` page builds its links with a script 300 ms after loading, so plain HTTP would stop at `/js/1`. The
browser waits for `#links a` (the site's ready selector), then the normal link extractor reads the rendered page. Depth
2 from `/js/1` reaches exactly 5 pages, because `/js/4` is linked from both `/js/2` and `/js/3` and the seen set keeps
it once.

#### 11.2 Browser demo (local, about 40 s)
| Script | What it does | You should see (RESULT: PASS) |
|---|---|---|
| `scripts/demo-browser.sh` | 2 workers crawl `testsite-browser` from `/js/1`, then a page that looks like a Cloudflare challenge | Raw HTML has 0 links; exactly 5 pages (depths `0:1 1:2 2:2`), all recorded as `Browser`; 0 image requests; at most 1 robots.txt request; at most 5 page loads in any second (the site's 5 req/s); the challenge task `DeadLettered` with "Bot challenge" in its error, requested once (no retry) |

**Why the challenge isn't retried:** a challenge is a permanent failure by design. Retrying would just be a slower
attempt to get past it. The worker also stops sending page loads to that host. Restarting the workers resets this.

#### 11.3 The three live sites (about 50 minutes)
| Script | What it does | You should see (RESULT: PASS) |
|---|---|---|
| `scripts/demo-live-sites.sh` | **Live sites:** 4 workers crawl all three sites in parallel from their seeded settings | **≥ 100 valid documents per site and ≥ 500 forum pages**; every Artifact Hub fetch done in the browser; Artifact Hub table blocks; a stars snapshot for every package; 0 bot challenges; 0 forum `/u/` (user) pages. It prints per-site totals, the forum's pages per depth, rejection reasons, the top concepts and worker memory/CPU |

What the run on 2026-11-30 gave (yours will differ a little, because the sites change):
```
artifacthub          145 pages fetched,  136 documents,   2 rejections, 47.5 min
jenkins-community    600 pages fetched,  551 documents,   0 rejections, 36.6 min
jenkins-io           300 pages fetched,  219 documents,  30 rejections, 23.3 min
forum pages by depth (listing pages stay at depth 0): 0: 49, 1: 551
rejection reasons:   jenkins-io: no documentation content element: 30     (the /doc/developer/ guide has another layout)
                     artifacthub: no README …: 2                         (packages whose publisher provides no README; 3 after the fix)
worker resources:    memory max 300–460 MiB per worker (median about 280), CPU max about 55–65 %, idle most of the time
```
**How to read it:**
- **Rejections are expected and useful.** They are pages the crawler fetched but deliberately didn't store, each with its
  reason. A sudden jump in one reason would mean a site changed its layout.
- **Why about 50 minutes, not 12.5 + 20 + 5 run side by side:**
  - Each site's limit is respected, but the 4 workers share one queue.
  - A worker holding an Artifact Hub task waits up to 5 s for that site's next token, while forum and jenkins.io tasks
    queue behind it, so the slowest site sets the pace (head-of-line blocking, already noted in ADR 0011).
  - **Artifact Hub crawled alone took 12.1 min**: 146 page loads exactly 5 s apart, all first-time successes.
  - Spreading work across sites is future work.
  - One other Artifact Hub-only run took 27.1 min, because of four 1–5 minute pauses with no errors or retries. A logged
    re-run didn't show them, so their cause isn't known.
- **The first run printed one FAIL:** 3 packages had no stars snapshot, because the page was treated as ready before
  its star count appeared.
  - The ready selector was fixed (ADR 0015).
  - The Artifact Hub runs afterwards gave 136 documents, every one with stars, 0 dead letters, and **0 new versions** on
    re-crawl: changing star counts don't create versions.
- **Why the CPU median is 0 %:** the workers mostly wait for rate-limit tokens. Memory goes up to about 460 MiB when
  Chromium is running.

Look at the results:
```sql
-- Pages fetched in the browser vs over HTTP
select f.fetch_mode, count(*) from page_fetches f group by 1;

-- Artifact Hub packages: fields read from the rendered page; stars as a metric (outside the hash)
select v.title, v.site_fields->>'kind' as kind, v.site_fields->>'version' as version,
       v.site_fields->>'publisher' || '/' || (v.site_fields->>'repository') as source, v.site_fields->>'license' as license,
       (select m.stars from metrics_snapshots m where m.document_id = d.id order by m.captured_at desc limit 1) as stars
from documents d join document_versions v on v.id = d.current_version_id
where v.site_fields->>'site' = 'artifacthub' order by stars desc nulls last limit 10;

-- A README parameter table, stored as a table block (Param | Type | Default | Description)
select b.caption, b.header, b.rows from content_blocks b join document_versions v on v.id = b.document_version_id
where v.title = 'buildah' and b.block_type = 'table';

-- The forum crawl's shape: listing pages at depth 0, topics at depth 1
select depth, case when url like '%/t/%' then 'topic' else 'listing' end as kind, count(*)
from crawl_tasks t join crawl_jobs j on j.id = t.crawl_job_id
where j.site_id = 'jenkins-community' and t.status = 'Succeeded' group by 1, 2 order by 1;
```

### 12. Authenticated API and search (P10)

How an API request is checked and answered:
```mermaid
sequenceDiagram
    autonumber
    actor You
    participant API
    participant PG as PostgreSQL
    You->>API: POST /auth/token {username, password}
    API->>PG: the user's PBKDF2 hash
    API-->>You: 200 {accessToken (60 min), role} or 401
    You->>API: GET /search?q=… with Authorization: Bearer token
    API->>API: signature, issuer, audience, expiry valid? else 401
    API->>API: role allowed by the endpoint's policy? else 403
    API->>PG: websearch_to_tsquery @@ search_vector (GIN), ts_rank, ts_headline
    API-->>You: 200 {items, page, pageSize, total}
```

#### 12.1 Users and tokens
**Shows:** the API issues its own JWTs (ADR 0008). The migrator stores the users `admin` and `viewer` with **hashes** of
`SEED_ADMIN_PASSWORD` and `SEED_VIEWER_PASSWORD`, never the passwords, and `POST /auth/token` exchanges a username and
password for a token signed with `JWT_SIGNING_KEY`.
```bash
docker compose up --build -d          # rebuilds the API image; the migrator applies AddUsers and seeds the users
docker compose logs migrator | tail -2   # "Migrations applied and users seeded; exiting"

ADMIN_PW=$(grep '^SEED_ADMIN_PASSWORD=' .env | cut -d= -f2-)
curl -s -X POST localhost:8080/auth/token -H 'content-type: application/json' \
     -d "{\"username\":\"admin\",\"password\":\"$ADMIN_PW\"}"
# {"accessToken":"eyJhbGciOiJIUzI1NiIs…","tokenType":"Bearer","expiresAt":"…(now + 60 min)…","role":"admin"}

curl -s -w ' [%{http_code}]\n' -X POST localhost:8080/auth/token -H 'content-type: application/json' \
     -d '{"username":"admin","password":"wrong"}'
# {"type":"…","title":"Unauthorized","status":401,"detail":"Invalid username or password."} [401]
# An unknown username gets exactly the same answer.
```
```sql
select username, role, left(password_hash, 12) || '…' as hash, length(password_hash) from users order by username;
-- admin  | Admin  | AQAAAAIAAYag… | 84
-- viewer | Viewer | AQAAAAIAAYag… | 84
```
**Why:**
- **The hash** is ASP.NET Core's `PasswordHasher` format: version 3, PBKDF2 with HMAC-SHA512, 100,000 iterations and a
  random salt (the `AQAAAAIAAYag` prefix encodes those settings). Two users with the same password get different hashes.
- **Changing a password** in `.env` takes effect on the next `docker compose up`: the migrator upserts both users on the
  username.
- **The same 401 for a wrong password and an unknown user,** with the same hashing work, so the answer and its timing
  don't reveal which usernames exist.
- **The token** carries `sub`, `name` and `role`, and expires after 60 minutes. To see the claims locally (never paste
  a live token into a website), decode its middle part:
  ```bash
  TOKEN=$(curl -s -X POST localhost:8080/auth/token -H 'content-type: application/json' \
          -d "{\"username\":\"viewer\",\"password\":\"$(grep '^SEED_VIEWER_PASSWORD=' .env | cut -d= -f2-)\"}" \
          | python3 -c 'import sys,json; print(json.load(sys.stdin)["accessToken"])')
  python3 -c 'import sys,base64; p=sys.argv[1].split(".")[1]; print(base64.urlsafe_b64decode(p+"="*(-len(p)%4)).decode())' "$TOKEN"
  # {"aud":"scraper-api","iss":"scraper-api","exp":…,"iat":…,"nbf":…,"sub":"…","name":"viewer","role":"viewer"}
  ```
  Anyone can read the claims; only the key holder can produce a valid signature.
- The API refuses to start when `JWT_SIGNING_KEY` is missing or shorter than 32 characters
  (`docker compose logs api` then names the variable).

#### 12.2 Roles: every endpoint needs a token, except `/health`
**Shows:** two roles. An **admin** may call everything; a **viewer** may only read. Missing, forged or expired tokens get
401, a viewer on an admin endpoint gets 403, and every error is a ProblemDetails body (`application/problem+json`).
```bash
VIEWER=$(curl -s -X POST localhost:8080/auth/token -H 'content-type: application/json' \
     -d "{\"username\":\"viewer\",\"password\":\"$(grep '^SEED_VIEWER_PASSWORD=' .env | cut -d= -f2-)\"}" \
     | python3 -c 'import sys,json; print(json.load(sys.stdin)["accessToken"])')

curl -s -o /dev/null -w '%{http_code}\n' localhost:8080/health                                  # 200: public
curl -s -i -X POST localhost:8080/crawls -H 'content-type: application/json' -d '{"siteId":"testsite"}' | head -12
# HTTP/1.1 401 Unauthorized … WWW-Authenticate: Bearer … {"type":"…","title":"Unauthorized","status":401}
curl -s -X POST localhost:8080/crawls -H "authorization: Bearer $VIEWER" -H 'content-type: application/json' -d '{"siteId":"testsite"}'
# {"type":"…","title":"Forbidden","status":403}: a viewer may not start crawls
curl -s -o /dev/null -w '%{http_code}\n' -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" \
     -H 'content-type: application/json' -d '{"siteId":"testsite"}'                              # 202: the admin may
```
Open http://localhost:8080/scalar: every operation except `/health` and `/auth/token` shows a lock. Paste a token into
the **Bearer** authentication field (Scalar sends it as `Authorization: Bearer …`), then "Send" works.

**Why:**
- **Default deny:** a fallback policy requires a signed-in user on every endpoint, so an endpoint added without a
  policy is closed, not open. Only `/health`, `/auth/token` and the API docs opt out.
- **Admins can do what viewers can:** the viewer policy admits both roles, so the hierarchy lives in one place
  (`Auth/Policies.cs`), not in the tokens.
- **The DLQ retry moved to the brief's path,** `POST /dlq/{id}/retry`. The `{id}` is the dead-letter entry's id. The old
  `/dead-letters/{taskId}/retry` is gone (404).

#### 12.3 Crawls: list, follow, stop
**Shows:** everyone signed in sees every crawl and its progress; only an admin starts or stops one. Stopping skips the
remaining tasks without a single request to the site, and deletes nothing.
```bash
curl -s "localhost:8080/crawls?pageSize=2" -H "authorization: Bearer $VIEWER" | python3 -m json.tool
# {"items":[{"id":"…","siteId":"…","mode":"Full","status":"Completed",…,"tasks":{"queued":0,…,"total":…}},…],"page":1,"pageSize":2,"total":…}
curl -s "localhost:8080/crawls?status=bogus" -H "authorization: Bearer $VIEWER"   # 400: "Use one of: Pending, Running, …"

# Stop a crawl: the 585-page TestSite tree takes about 2 minutes at 5 req/s, so cancel it after 10 seconds.
docker compose up -d worker
JOB=$(curl -s -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' \
      -d "{\"siteId\":\"testsite\",\"seeds\":[\"http://testsite:8080/tree/stop-$(date +%s)\"]}" \
      | python3 -c 'import sys,json; print(json.load(sys.stdin)["jobId"])')
sleep 10
curl -s -X POST localhost:8080/crawls/$JOB/cancel -H "authorization: Bearer $VIEWER"   # 403: viewers can't stop crawls
curl -s -X POST localhost:8080/crawls/$JOB/cancel -H "authorization: Bearer $TOKEN"    # 202 {"id":"…","status":"Cancelled"}
curl -s -X POST localhost:8080/crawls/$JOB/cancel -H "authorization: Bearer $TOKEN"    # 409 "… is already Cancelled."
sleep 5
curl -s localhost:8080/crawls/$JOB -H "authorization: Bearer $VIEWER" | python3 -m json.tool
# "status": "Cancelled", "finishedAt": "…", "tasks": {"queued": 0, "inProgress": 0, "succeeded": 48, …, "skipped": 337, "total": 385}
docker compose logs --no-log-prefix testsite | grep -c "^HIT .*/tree/stop-"   # run it twice, seconds apart: the same number
```
A crawl's statuses:
```mermaid
stateDiagram-v2
    [*] --> Running: POST /crawls
    Running --> Completed: no task queued, in progress or retrying
    Running --> Cancelled: POST /crawls/{id}/cancel (admin)
    Running --> Failed: its seeds couldn't be queued
    Completed --> Running: POST /dlq/{id}/retry of one of its tasks
    Completed --> [*]
    Cancelled --> [*]
    Failed --> [*]
```
**Why:**
- **Nothing is pulled out of the queue.** The work queue is shared by every crawl, so one crawl's messages can't be
  removed. The workers already check the job before each task: for a cancelled job they mark the task `Skipped` ("job
  stopped") without fetching. The queue drains in seconds; the one task being fetched at that moment finishes.
- **Nothing is deleted** (ADR 0010): the job keeps its tasks, pages and documents.
- **A retry can't restart a stopped crawl:** `POST /dlq/{id}/retry` for a task of a cancelled crawl answers 409. To crawl
  again, start a new crawl (`Incremental` re-visits the known pages cheaply).
- **The progress lists at most the 50 most recent failing or dead-lettered tasks,** and `errorCount` counts all of them.

#### 12.4 Raw pages and the dead-letter queue
**Shows:** what a fetch really received, and the parked failures an admin can retry.
```bash
PAGE=$(docker compose exec -T postgres psql -U scraper -d scraper -tAc "select page_id from page_fetches order by fetched_at desc limit 1")
curl -s localhost:8080/pages/$PAGE/raw -H "authorization: Bearer $VIEWER" | python3 -m json.tool | head -20
# {"pageId":"…","siteId":"testsite","url":"http://testsite:8080/…","removedAt":null,"fetchId":"…","fetchedAt":"…",
#  "fetchMode":"Http","statusCode":200,"headers":{"content-type":"text/html",…},"eTag":null,"lastModified":null,
#  "rawHtml":"<!doctype html>\n<html lang=\"en\">…"}

scripts/demo-dlq.sh                                                        # parks a URL in the DLQ, retries it through the API
curl -s "localhost:8080/dlq?pageSize=5" -H "authorization: Bearer $TOKEN"  # {"items":[{"id":"…","taskId":"…","url":"…","lastError":"…","attemptCount":4,…}],…}
curl -s -o /dev/null -w '%{http_code}\n' localhost:8080/dlq -H "authorization: Bearer $VIEWER"   # 403: the DLQ is admin-only
```
**Why:**
- **The raw HTML is a JSON string,** never served as `text/html`: scraped markup (and its scripts) can't run on the API's
  origin. `rawHtml` is null when nothing was stored (a 304, a redirect, a non-HTML body). The latest fetch is shown;
  every fetch stays in `page_fetches`.
- **`GET /dlq` lists only open entries:** a retried entry leaves the list; if the task fails again it is dead-lettered
  again and comes back with its new error.

#### 12.5 Documents and their versions
**Shows:** the stored documents as structured blocks (never only flat text), filtered by site, status and change date, and
each document's version history. Run `scripts/demo-versioning.sh` or `scripts/demo-content.sh` first so there is content.
```bash
curl -s "localhost:8080/documents?site=jenkins-io&status=active&pageSize=3" -H "authorization: Bearer $VIEWER" | python3 -m json.tool
# {"items":[{"id":"…","siteId":"jenkins-io","url":"…","kind":"Documentation","title":"…","status":"active",
#            "currentVersion":1,"changedAt":"…","firstSeenAt":"…","removedAt":null},…],"page":1,"pageSize":3,"total":…}
curl -s "localhost:8080/documents?status=removed" -H "authorization: Bearer $VIEWER"            # pages that answered 404/410
curl -s "localhost:8080/documents?from=2026-12-01T00:00:00Z&to=2026-12-02T00:00:00Z" -H "authorization: Bearer $VIEWER"
DOC=$(curl -s "localhost:8080/documents?pageSize=1" -H "authorization: Bearer $VIEWER" | python3 -c 'import sys,json; print(json.load(sys.stdin)["items"][0]["id"])')
curl -s localhost:8080/documents/$DOC -H "authorization: Bearer $VIEWER" | python3 -m json.tool | head -40
# … "title", "concepts":[…], "siteFields":{"site":"…",…}, "blocks":[{"ordinal":0,"type":"heading","text":"…","headingLevel":1},
#   {"ordinal":3,"type":"table","caption":…,"header":[…],"rows":[[…]]}, {"type":"code","language":"groovy","text":"pipeline {…"}], "latestMetrics":…
curl -s localhost:8080/documents/$DOC/versions -H "authorization: Bearer $VIEWER"
# [{"id":"…","versionNumber":2,"contentHash":"…","capturedAt":"…","title":"…","blockCount":…,"isCurrent":true},{"versionNumber":1,…}]
curl -s localhost:8080/documents/$DOC/versions/1 -H "authorization: Bearer $VIEWER"   # one version with its blocks (to compare two)
curl -s localhost:8080/documents/$DOC/metrics -H "authorization: Bearer $VIEWER"      # metrics snapshots, newest first ([] if none)
curl -s localhost:8080/sites -H "authorization: Bearer $VIEWER"                       # the configured sites (id, fetch mode, rate, budget)
curl -s localhost:8080/pages/$(curl -s localhost:8080/documents/$DOC -H "authorization: Bearer $VIEWER" \
     | python3 -c 'import sys,json; print(json.load(sys.stdin)["pageId"])')/raw -H "authorization: Bearer $VIEWER" | head -c 300
```
**Why:**
- **`changedAt` is when the current version was captured,** i.e. when the content last changed; `from` (inclusive) and
  `to` (exclusive) filter on it. A re-crawl that finds the same content changes nothing here (ADR 0009).
- **`status` is derived from the page:** `removed` once the page answered 404/410 (`pages.removed_at`); its document and
  versions stay readable. Omit `status` to get both.
- **Blocks keep their type and order** (heading, paragraph, list, code, table with its cells), as Phase 2 (RAG) needs.
- `siteFields` is the stored JSON as is; its `site` property says which shape it has (jenkins-io, forum topic, package).

#### 12.6 Full-text search
**Shows:** search over every current document, ranked title > headings > body, **including code blocks** (Jenkinsfiles,
YAML), with web-search syntax and highlighted snippets. Numbers below are from a `scripts/demo-content.sh` run (181
versions).
```bash
curl -s "localhost:8080/search?q=withCredentials&pageSize=3" -H "authorization: Bearer $VIEWER" | python3 -m json.tool
# {"items":[{"documentId":"…","siteId":"jenkins-io","url":"…","title":"Securing SCM credentials for Organization Folders",
#   "kind":"Documentation","rank":0.016,"snippet":"… Misuse of <mark>withCredentials</mark> around Pipeline steps …",…},…],"total":4}
curl -s "localhost:8080/search?q=docker%20agent&pageSize=3" -H "authorization: Bearer $VIEWER"
# "Using Docker with Pipeline" first; "Pipeline Syntax" shows a code match: "<mark>agent</mark> { <mark>docker</mark> &#39;maven:3.9.3-…"
curl -s "localhost:8080/search?q=%22declarative%20pipeline%22%20-scripted" -H "authorization: Bearer $VIEWER"  # an exact phrase, minus a word
curl -s "localhost:8080/search?q=kubernetes&site=jenkins-community" -H "authorization: Bearer $VIEWER"          # one site only
curl -s "localhost:8080/search?q=the" -H "authorization: Bearer $VIEWER"     # {"items":[],…,"total":0}: stop words only
curl -s "localhost:8080/search?q=" -H "authorization: Bearer $VIEWER"        # 400: "q" is required
```
```sql
select count(*) filter (where search_vector is null) as missing, count(*) as versions from document_versions;  -- 0 | 181
-- The index really serves the search predicate (with few rows the planner would rather scan, so forbid that first):
set enable_seqscan = off;
explain select id from document_versions where search_vector @@ websearch_to_tsquery('english', 'pipeline');
-- Bitmap Index Scan on ix_document_versions_search_vector
```
**Why** (ADR 0016):
- **One `tsvector` per version,** weighted title (A), headings (B), body and code (C), with a GIN index. `websearch_to_tsquery`
  understands quotes, `or` and `-word`; `ts_rank` orders the hits; `ts_headline` builds the snippet only for the
  returned page. **No `LIKE '%…%'`.**
- **It stays up to date by construction:** a version never changes, so the worker computes its vector once, in the same
  transaction as its blocks (`document_search_vector`, a SQL function the migration created and also used to backfill
  existing versions). A new current version needs no update, and removed pages are filtered out at query time.
- **Code is split for searching:** `docker.image` and `tekton.dev/v1` would otherwise be single tokens, so `docker` or
  `tekton` would miss them; the index turns `.` `/` `:` `=` in code into spaces.
- **Snippets are safe HTML:** the text is HTML-encoded (`&#39;` above) and only matches are wrapped in `<mark>`.

#### 12.7 The whole API in one file (for the video)
`scraper.http` walks through every endpoint in order: health, the two tokens, a viewer's 403, a crawl started, listed,
followed and stopped, documents, versions, raw page, two searches, the DLQ and a retry, and a request without a token.
Open it in VS Code with the **REST Client** extension and click "Send Request" above each block, top to bottom; the
passwords come from `.env` (`{{$dotenv …}}`) and each id is taken from an earlier response.

**You should see:** 200, 200, 403, 200, 202, 200, 200, 200, 200, 200, 200, 200, 200, 200, 202 (404 when the DLQ is empty),
403, 202, 409, 200 and 401.

### 13. Web UI (P11)

#### 13.1 Sign in, roles and the session cookie
**Shows:** the web UI is a back end for the front end: it signs in to the API **server-side** and keeps the API's token
in a sealed, httpOnly cookie, so the browser never sees the token. Pages behind the login redirect to it; admin pages
refuse viewers.
```bash
docker compose up -d --build web          # Next.js on http://localhost:8081
curl -s -o /dev/null -w '%{http_code} %{redirect_url}\n' localhost:8081/   # 307 http://localhost:8081/login?next=%2F
```
In a browser, open http://localhost:8081:
1. You land on `/login`. A wrong password shows "Invalid username or password."
2. Sign in as `viewer` (password `SEED_VIEWER_PASSWORD` from `.env`): the navy sidebar has Dashboard, Search and
   Documents; the top bar shows `viewer`, a **Viewer** badge, the theme menu (Light / Dark / System) and Sign out.
3. Open http://localhost:8081/crawls: "This page is for admins" inside the console (HTTP **403**). The same for `/dlq`.
4. DevTools → Application → Cookies: `scraper_session` is **HttpOnly**, **Secure**, **SameSite=Lax**, and its value is
   an unreadable seal (no `eyJ…` token inside). In the console, `document.cookie` is `""`.
5. Sign out → back on `/login`; `/` redirects there again. Sign in as `admin`: an **Admin** group (Crawls, Dead
   letters) appears in the sidebar and `/crawls` opens. Below 768 px the sidebar becomes a menu button.

**Why:**
- **The token stays on the server:** the login form posts to a Server Action, which calls `POST /auth/token` from the web
  container, seals the token with `SESSION_SECRET` (iron-session) and sets the cookie. Later pages call the API
  server-side with that token; the browser only ever talks to `:8081`.
- **Three layers of role checks:** `proxy.ts` answers 403 before an admin page renders, the admin layout checks again,
  and the API refuses the call anyway.
- **Expiry:** when the token's hour is up, the next page goes to `/login?expired=1` ("Your session expired") and the
  cookie is deleted.
- **CSRF:** Server Actions are POST-only and Next.js refuses one whose `Origin` doesn't match the host (checked: replaying
  the login action with `Origin: http://evil.example` is refused and sets no cookie). The cookie is also
  `SameSite=Lax`, so cross-site POSTs don't carry it.
- **`Secure` over plain HTTP:** browsers treat `http://localhost` as a secure context, so the Secure cookie works in local
  Docker. Opened through another host name or a LAN IP over plain HTTP, the browser drops it and login loops; use
  `localhost` (or HTTPS).

#### 13.2 The live dashboard, crawls and dead letters
**Shows:** the dashboard renders on the server, then keeps itself current by polling every 5 s, only while the tab is
visible. Admins also start and stop crawls and retry dead letters; viewers only watch.
```bash
docker compose up -d worker testsite      # something to crawl, and a worker to do it
```
1. Sign in as `admin`. The dashboard shows a health line (PostgreSQL, Redis, RabbitMQ, tasks waiting, workers), the
   latest crawl as a strip and six status cells (queued, in progress, succeeded, skipped, failed and retrying,
   dead-lettered), recent errors, recent crawls, **Start a crawl** and **Dead letters**.
2. Start a crawl: Site **Scraper Test Site**, Mode **Full**, **Start crawl** → "Started a full crawl of testsite with 1
   seed. Follow it live". Within seconds the strip and the counts move **without reloading the page**. (The site
   select starts empty on purpose: no accidental crawl of a live site.)
3. Switch to another tab for a while and come back: the counts catch up at once. DevTools → Network shows
   `/bff/dashboard` about every 5 s while the tab is visible, and nothing while it is hidden. The browser never calls
   `:8080`.
4. **Crawls** lists every crawl (filters for site and status). Open the running one (its page polls too) and press
   **Stop** → confirm → toast "Crawl stopped. Its remaining tasks are skipped without a request." → status Cancelled.
5. **Dead letters** lists pages that failed for good (`scripts/demo-dlq.sh` makes one). **Retry** → confirm → "Requeued
   from attempt 1. Its crawl is running again."
6. Sign in as `viewer`: the same live panels, without Start a crawl, Dead letters or links to crawl pages.

**Why:**
- **Server first, then polling:** the page arrives complete (no spinner), and TanStack Query refetches the same data from
  a GET route handler (`/bff/dashboard`) every 5 s; `refetchIntervalInBackground: false` stops it in a hidden tab.
  Polling rather than server-sent events: counts change about once a second, and a 5 s poll needs no streaming
  endpoint.
- **Actions are Server Actions:** Start, Stop and Retry post to the web server, which checks the admin role and calls the
  API with the session's token. A 401 from the API sends the browser through `/session-expired` to the login page.

#### 13.3 Search
**Shows:** full-text search across all three sites from the UI, with the matches highlighted. Run
`scripts/demo-content.sh` first for real jenkins.io and forum content.
1. **Search** without words shows how to search (quotes, minus, `or`).
2. Search `withCredentials`: a few documents, each with its site, URL, the snippet with **withCredentials** highlighted,
   and when it last changed. The URL is a plain GET (`/search?q=withCredentials`), so results can be bookmarked.
3. Search `"declarative pipeline" -scripted` with Site **jenkins.io**: only pages with that phrase and without the word.
4. Search `pipeline`: a pager ("21–40 of 122 documents", Previous / Next).

**Why:** the snippets come from PostgreSQL's `ts_headline` through the API, already HTML-encoded with the matches in
`<mark>`; the web server still passes them through an allowlist (`sanitize-html`: `<mark>` only, every other tag
escaped to text) before rendering. That snippet component is the only place in the app allowed to render raw HTML (an
ESLint rule refuses it anywhere else).

#### 13.4 Documents, versions and the raw fetch
**Shows:** each stored document as its cleaned structure (tables as tables, code as highlighted code), with its source,
fields, counters and versions, and a block-by-block comparison of two versions.
1. **Documents** lists what the crawlers stored, most recently changed first; filter by site, status (Active, Removed)
   and change date. A removed page shows a red **Removed** badge.
2. Open a jenkins.io Pipeline page: headings, paragraphs, lists, **tables with their header row**, and **Jenkinsfile code
   highlighted** (light and dark), each code block with its language and a Copy button. Blocks whose page didn't name a
   language say "(detected)" when the code is recognisable (a Jenkinsfile, YAML, shell, a Dockerfile, JSON, XML), else
   they stay plain. The side panel shows versions, concepts (`docker`, `plugin:git`, …), the site's own fields and
   the metrics snapshots (forum likes, views, replies; Artifact Hub stars).
3. **Raw fetch** (under the title) shows what the crawler received: status, fetch mode, validators, response headers and
   the HTML as escaped text.
4. Run `scripts/demo-versioning.sh`, open its document (Documents → site Scraper Test Site (versioning demo)) and press
   **Compare** in Versions: "Version 2 → version 3", side by side, the changed words struck through (older) and
   underlined (newer); runs of unchanged blocks fold away.

**Why:**
- **Highlighting happens on the server** (Shiki with a fixed grammar list and its JavaScript engine): the browser gets
  coloured markup, no highlighter, and the output is React elements, not an HTML string.
- **The comparison works on the stored blocks**, not on flattened text: a changed table cell shows up as a changed table,
  and a paragraph's changed words are marked.

#### 13.5 Loading, errors, security headers and the end-to-end tests
**Shows:** what the UI does when data is slow or missing, the headers that limit what a page may do, and the automated
browser tests that walk the flows above.
1. `curl -sI localhost:8081/login`: `content-security-policy` with a `'nonce-…'` that changes on every request, plus
   `referrer-policy: no-referrer`, `x-content-type-options: nosniff` and `permissions-policy`.
2. Open http://localhost:8081/no-such-page: "Nothing here" (HTTP 404). Stop the API (`docker compose stop api`) and
   reload a document: "This document couldn't be loaded" with **Try again**; `docker compose start api`, then Try again.
3. In `src/Scraper.Web`: `pnpm exec playwright install chromium` once, then `pnpm e2e`: about 20 tests in under a minute,
   all `passed` (screenshots are skipped unless `SCREENSHOTS=1`). The setup makes its own pages on TestSite (a page with
   two versions, a removed page, a page with a table and a Jenkinsfile, 21 pages for paging) and never crawls a live site.

**Why:** scripts run only with that request's nonce, so a script injected into a page can't run; and the API token never
reaches the browser at all (the tests check the cookie flags, the HTML and every loaded script).

**Screenshots** (from `SCREENSHOTS=1 pnpm e2e screenshots`):

| Dashboard (admin) | Document with highlighted code |
|---|---|
| ![Dashboard](docs/screenshots/dashboard-light-1440.png) | ![Document](docs/screenshots/document-dark-1440.png) |
| **Search** | **Version comparison** |
| ![Search](docs/screenshots/search-light-1440.png) | ![Compare](docs/screenshots/compare-dark-1440.png) |

### 14. Benchmark and sample data (P12)

#### 14.1 The scaling benchmark (about 10 minutes)
**Shows:** what more workers add when the site allows it, and that the rate limit caps them when it doesn't.

```bash
scripts/benchmark-scaling.sh 3          # 3 rounds instead of the committed 5: about 7 minutes
column -s, -t docs/benchmark/summary.csv | cut -c1-150
```

**You should see:** every run `RESULT: PASS`, then `check-rate.sh` PASS, and a summary like the committed one:
`bench` 1 / 2 / 4 workers ≈ 37 / 18 / 8.7 s (≈ 940 / 1970 / 4000 pages/min, speedup ≈ 4.3), and `testsite` with 4
workers ≈ 121 s = ≈ 290 pages/min (the 300 pages/min limit). The script rewrites `docs/benchmark/`; restore the
committed results with `git checkout docs/benchmark` if you don't want to keep yours.

**Why:** each worker handles one task at a time and spends most of it waiting 50 ms for the page, so N workers wait in
parallel. On `testsite` the shared Redis token bucket allows 5 requests per second, whatever the number of workers.
The analysis is in [`docs/benchmark/README.md`](docs/benchmark/README.md).

#### 14.2 The sample export
**Shows:** 100+ documents per site as JSON, with licence notices: cleaned documents (blocks, tables, links, versions,
metrics) for jenkins.io and Artifact Hub, and metadata and links only for the forum, whose posts have no stated licence.
It needs crawled data: step 11.3 (or `scripts/demo-live-sites.sh`) and `scripts/demo-versioning.sh`.

```bash
scripts/export-sample.sh licences      # Artifact Hub: own licence / source repository's licence / neither
scripts/export-sample.sh               # writes data/sample/*.json and checks them
scripts/export-sample.sh jenkins-community   # or only some sites (then checks all four files)
python3 -c "import json; d = json.load(open('data/sample/artifacthub.json')); print(json.dumps(d['documents'][0]['attribution'], indent=2))"
```

**You should see:** the checks end with `RESULT: PASS`:
- at least 100 full documents for jenkins-io and artifacthub, and at least 100 documents (metadata and links only) for
  jenkins-community;
- 0 documents missing a field, blocks or licence (and no forum document with post text);
- at least one document with two or more versions (the TestSite `/editable` page with 3).

An Artifact Hub attribution names the publisher, the licence and its SPDX URL, and `licenseSource` (`package`, or
`repository` with the checked LICENSE file).

**Why:** the export reads the database directly (one read-only SQL query, `scripts/export-sample.sql`), because the API
has no links. A package whose publisher names no licence takes its source repository's licence from the hand-checked
[`docs/compliance/artifacthub-repository-licences.csv`](docs/compliance/artifacthub-repository-licences.csv). Without
either, only its metadata and link are exported. The forum names no licence for its posts (checked 2026-12-03,
`docs/compliance/sites.md`), so every forum topic is exported that way too. Licences and attribution: [`data/sample/README.md`](data/sample/README.md).

#### 14.3 Real version changes from the forum (at least 12 h after the live crawl)
**Shows:** a re-crawl turns topics with new replies into version 2, while the volatile counters only add metrics
snapshots (no new version).

```bash
# 4 workers, then an incremental crawl of the forum's seeded listings and known topics (about 20 minutes at 0.5 req/s)
bash -c 'source scripts/lib.sh && ensure_stack && workers 4 && start_crawl https://community.jenkins.io/latest jenkins-community Incremental'
# when the crawl shows Completed (web UI or GET /crawls/{id}):
scripts/export-sample.sh                                      # lists the documents with two or more versions
docker compose up -d --no-deps autoscaler                     # "workers 4" stopped the autoscaler; start it again
```

**You should see:** the export's multi-version list now includes forum topics that got new replies (`… (2 versions)`):
on 2026-12-03, 2 of 552 after 17 h. Most pages answer `304 Not Modified` (Discourse sends validators, and the crawl asks
conditionally), so only the changed topics get a new version and a new metrics snapshot. A full crawl would refresh
every topic's counters.

```bash
bash -c 'source scripts/lib.sh && sql "select f.status_code, count(*) from page_fetches f join crawl_tasks t on t.id = f.crawl_task_id
  where t.crawl_job_id = (select id from crawl_jobs where site_id = '\''jenkins-community'\'' order by started_at desc limit 1) group by 1"'
# 200 | ~50 (the listing pages and the changed topics)
# 304 | ~550
```

### 15. Build the report (P13)
**Shows:** the report PDF is built from the repository: Mermaid diagrams rendered to PNG, then Markdown to PDF. No
stack and no `.env` are needed, only Docker.
```bash
scripts/build-report.sh
```
**You should see:** `ok` for each of the 7 diagrams (`docs/report/img/*.png`), "every linked image exists",
`docs/report/report.pdf` written, then `RESULT: PASS`. The first run pulls two images (`minlag/mermaid-cli:12.0.1`,
`pandoc/extra:3.14.0-ubuntu`, about 1.2 GB together).

**Why:** the report is Markdown in the repository, so it diffs in pull requests and its diagrams are code. Both tools
run from pinned Docker images, so nothing is installed locally and the PDF is the same on any machine. The fault-tolerance
results it quotes are the captured script outputs in `docs/report/evidence/`, not the expected outputs above.

### 16. Autoscaling on queue length (P14)
**Shows:** the worker count follows the work queue by itself, within limits, and removing workers while they work loses
nothing.

```mermaid
flowchart LR
    poll["every 5 s: ready messages<br/>(crawl.tasks) and running workers"] --> wanted["wanted = ceil(ready / 20),<br/>clamped to 2..4"]
    wanted -->|"more than running"| out["scale out at once<br/>(unless within 30 s of the last change)"]
    wanted -->|"fewer, for 60 s"| in["scale in to the highest count<br/>wanted in those 60 s"]
    wanted -->|"same"| hold["hold"]
    out --> compose["docker compose up -d --no-recreate<br/>--scale worker=N worker"]
    in --> compose
    compose -->|"scale-in: SIGTERM,<br/>finish and ack the current task"| poll
```

By hand (the defaults: min 2, max 4, 20 waiting tasks per worker, 30 s cooldown, 60 s scale-in delay):
```bash
docker compose logs autoscaler | grep -E 'started|Scaling'   # "Autoscaler started: workers 2..4, …"
curl -s localhost:8080/autoscaler -H "authorization: Bearer $TOKEN"   # token from Everyday commands (viewer is enough)
# {"state":"running","minWorkers":2,"maxWorkers":4,"messagesPerWorker":20,"currentWorkers":2,"targetWorkers":2,
#  "queueLength":0,"updatedAt":"…","recentDecisions":[{"at":"…","from":1,"to":2,"queueLength":0,"reason":"below the minimum of 2"}]}
curl -s -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' \
     -d "{\"siteId\":\"testsite-bench\",\"seeds\":[\"http://testsite-bench:8080/delay/300/tree/m$(date +%s)\"]}"
docker compose logs -f autoscaler                            # within ~10 s: "Scaling worker 2 → 4: queue 167 ready, 20 per worker"
```
**You should see:** the dashboard's **Autoscaling** panel (http://localhost:8081) shows `Workers 2 → 4`, then `Workers 4`
while the queue drains (about 45 s), and a minute after the queue is empty
`Scaling worker 4 → 2: queue 0 ready, 20 per worker, lower for 60 s` (or two steps, 4 → 3 → 2, when a reading during
the drain still wanted 3). `docker compose stop autoscaler` makes the panel
say "Autoscaler stopped; worker count is fixed" within 30 s; `docker compose up -d --no-deps autoscaler` brings it back.

The scripted version (about 3 minutes; short settings: 10 s cooldown, 20 s scale-in delay):
```bash
scripts/demo-autoscale.sh
```
**You should see** `RESULT: PASS` after two parts (captured run: [`docs/report/evidence/demo-autoscale.txt`](docs/report/evidence/demo-autoscale.txt)):
- **Part 1:** workers 2 → 4 during the 585-page crawl, 585/585 tasks succeeded, 585 fetch rows, 0 duplicate URLs,
  `max(attempt_count) = 1`; then back to 2 (directly, or via 3), with the decisions in the log and in `GET /autoscaler`.
- **Part 2:** while 4 workers crawl, the autoscaler is recreated with `AUTOSCALER_MAX_WORKERS=2` and logs
  `Scaling worker 4 → 2: above the maximum of 2`. Both stopped workers log `Finished in-flight task, acked`, and the
  crawl again completes with every task run exactly once.

**Why:**
- **Compose does the scaling** (ADR 0018): the autoscaler runs the same `docker compose up --scale` a person would,
  so the new workers get the compose file's settings, and on scale-in Compose stops the highest-numbered workers with
  `stop_grace_period: 30s`. That is SIGTERM, so each worker finishes and acks its current task first (P5).
- **Scale out fast, scale in slowly:** a crawl's queue dips and refills as pages add their links, so workers are only
  removed after a lower count has been wanted for the whole delay (hysteresis), and never within the cooldown.
- **The live sites don't get faster with more workers:** their shared rate limits (1, 0.5 and 0.2 req/s) are already
  used up by 1–2 workers (P12). Scaling pays off when the site allows more, like `testsite-bench`.
- **The cost:** the autoscaler holds the Docker socket, which is root on the host. It publishes no port, takes no input,
  and its one command only varies N. Fine for a local demo, not for a shared host.
- **Pinning a count:** `docker compose stop autoscaler` first. A host `docker compose up -d` resets the workers to 1
  until the autoscaler's next poll (5 s) brings them back to 2. The demo scripts stop and restart it themselves.

When you're done, clean up with `docker compose down -v` (deletes all data; `.env` stays).

## Reproducing the results

The benchmark and the sample data (P12) come from scripts; their output is committed.

| What | Command | Time | Output |
|---|---|---|---|
| Scaling benchmark: 5 interleaved rounds of 1, 2 and 4 workers on `testsite-bench`, then one politeness run (4 workers, `testsite`) and the rate proof | `scripts/benchmark-scaling.sh` (`scripts/benchmark-scaling.sh 3` for 3 rounds) | about 10 min | `docs/benchmark/`: `results.csv` (raw), `summary.csv`, `stats.csv`, `environment.txt`, `check-rate.txt`, `scaling.png` |
| Only the summary and chart, from an existing `results.csv` | `uv run scripts/benchmark-chart.py` | seconds | `docs/benchmark/summary.csv`, `scaling.png` |
| Live crawl of the three sites (4 workers, each site's own rate limit) | `scripts/demo-live-sites.sh` (look for an Artifact Hub maintenance banner first) | about 50 min | documents in the database |
| Count Artifact Hub packages with a licence (only those count toward 100) | `scripts/export-sample.sh licences` | seconds | the two counts |
| A document with several versions from TestSite | `scripts/demo-versioning.sh` | under a minute | `/editable/<key>`, 3 versions |
| Forum topics with new replies: re-crawl at least 12 h after the live crawl | an incremental `POST /crawls` for `jenkins-community` ([step 14.3](#143-real-version-changes-from-the-forum-at-least-12-h-after-the-live-crawl)) | about 20 min | version 2 and a new metrics snapshot for topics that changed (the rest answer 304) |
| The export and its checks | `scripts/export-sample.sh` | seconds | `data/sample/*.json` and the PASS/FAIL checks |
| Autoscaling: scale out, drain, scale in, and scale-in under load (P14) | `scripts/demo-autoscale.sh` | about 3 min | PASS/FAIL checks; captured in `docs/report/evidence/demo-autoscale.txt` |

**Prerequisites:** the stack running (`docker compose up --build -d`) with a `.env`;
[uv](https://docs.astral.sh/uv/) for the chart (it installs the pinned matplotlib 3.11.2 by itself; without uv:
`pip install matplotlib==3.11.2`, then `python3 scripts/benchmark-chart.py`). For quiet numbers, close other apps, keep
the Mac on mains power and don't use it during the benchmark. Docker Desktop's CPU and memory allocation (Settings →
Resources) limits how far scaling can go; `environment.txt` records it.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `docker compose up` stops with "required variable … is missing a value" | `.env` is missing or incomplete: see [Getting started](#getting-started). |
| The migrator logs one `fail:` line about `__EFMigrationsHistory` | Harmless: on an empty database EF looks for its history table before creating it. |
| Postgres or RabbitMQ rejects the password | Their data volume was created with an older password. Run `docker compose down -v` (deletes the data) and start again. |
| A demo script prints FAIL | Each check line shows what it got and expected. Make sure the images are current (`docker compose up --build -d`) and look at `docker compose logs worker`. |
| Browser tests fail with "Executable doesn't exist at …/ms-playwright/…" | Chromium for this Playwright version isn't installed on your machine: run the install command in the [Tests](#tests) table once. The worker image already contains it. |
| A browser crawl's tasks are dead-lettered with "Bot challenge" | The site answered with a challenge page. That's the intended stop: never bypass it; see `docs/compliance/sites.md` for the fallback rule. Restart the workers (`docker compose up -d --force-recreate worker`) before crawling that host again. |
| Artifact Hub pages time out or the site shows a banner | Check for an announced maintenance window (`docs/compliance/sites.md`) and crawl outside it. |
| Signing in to the web UI loops back to `/login` | The session cookie is `Secure`: browsers keep it on `http://localhost` but drop it on other plain-HTTP hosts (a LAN IP, a custom host name). Open the UI as `http://localhost:8081`, or put it behind HTTPS. |
| The `web` container exits with "Web UI configuration: …" | A setting is missing or too short (`SESSION_SECRET` needs 32+ characters): see [Getting started](#getting-started). The message names each problem. |
| A `--scale worker=N` count doesn't hold, or the workers change on their own | The autoscaler corrects the count within 5 s. Stop it first (`docker compose stop autoscaler`) to pin a count, and start it again with `docker compose up -d --no-deps autoscaler`. |
| The `autoscaler` container exits with "Could not read this container's compose project" | It can't reach the Docker socket. It needs `/var/run/docker.sock` mounted (as in `docker-compose.yml`) and runs as root to use it; on a host whose socket is elsewhere, adjust the mount. |
| A port is already in use | Postgres, Redis and RabbitMQ (AMQP) are published on 5434, 6381 and 5673 to avoid local instances on 5432/6379/5672. Change the mapping in `docker-compose.yml` if needed. |

## Documentation

| Where | What |
|---|---|
| [`docs/decisions/`](docs/decisions/) | Architecture decision records (ADRs 0001–0018) |
| [`docs/benchmark/`](docs/benchmark/) | The scaling benchmark: results, chart, analysis (P12) |
| [`data/sample/`](data/sample/) | Sample export: cleaned documents per site as JSON, with licence notices (P12) |
| [`docs/report/`](docs/report/) | The report (`report.md` → `report.pdf`), its diagrams, the captured demo evidence and the video script (P13) |
| [`scraper.http`](scraper.http) | The API walkthrough used in the video (VS Code REST Client) |
| [`docs/plans/`](docs/plans/) | Approved plan for each step, with what changed during implementation; [index and numbering](docs/plans/README.md) |
| [`docs/compliance/sites.md`](docs/compliance/sites.md) | robots.txt, terms and rate limits per site |
| [`docs/CHANGELOG.md`](docs/CHANGELOG.md) | Every notable change, newest first |
| [`CLAUDE.md`](CLAUDE.md) | Project rules, layout and conventions |
