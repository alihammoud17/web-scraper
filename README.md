# Distributed Web Scraper

A distributed crawler for **Jenkins & CI/CD automation** content, built on .NET 10. Workers share a RabbitMQ queue and
Redis state, results go into PostgreSQL, and a Blazor dashboard shows them.

**Status:** Phase 1, P9 JS rendering and pagination (milestone M3, content pipeline): stateless workers consume a
RabbitMQ work queue, crawl politely (robots.txt, a rate limit shared by all workers, retries) and survive killed workers,
timeouts, 429s and failing URLs. All three sites are crawled: jenkins.io and the Jenkins community forum over plain HTTP,
Artifact Hub in a headless Chromium (Playwright, worker only). Every page is cleaned, extracted with CSS selectors,
validated and stored as a versioned document with structured blocks and shared concepts (ADRs 0013–0015); counters go to
metrics snapshots. The forum's listing pages don't count as depth, so a crawl reaches 500+ pages. The API with auth and
search (P10) comes next. Plans and milestones: [`docs/plans/README.md`](docs/plans/README.md).

## Contents

1. [Target sites](#target-sites)
2. [Prerequisites](#prerequisites)
3. [Getting started](#getting-started)
4. [Services and URLs](#services-and-urls)
5. [Everyday commands](#everyday-commands)
6. [Tests](#tests)
7. [Manual testing](#manual-testing)
8. [Troubleshooting](#troubleshooting)
9. [Documentation](#documentation)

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
   | `JWT_SIGNING_KEY` (32+ characters), `SEED_ADMIN_PASSWORD`, `SEED_VIEWER_PASSWORD` | Auth (from P10 on) |
   | `CRAWLER_USER_AGENT` | The bot's name plus a real contact address; every site sees it |
   | `CRAWLER_PROBE_URL` | Optional; leave empty (see [Manual testing, step 9](#9-shared-rate-limit-8-workers-one-site-budget)) |
   | `QUEUE_MAX_ATTEMPTS`, `QUEUE_RETRY_DELAYS`, `CRAWLER_ATTEMPT_TIMEOUT_SECONDS` | Optional retry tuning (defaults 5 attempts; 5 s, 30 s, 2 min, 10 min; 30 s). The demo scripts set short values themselves |

2. Start everything:
   ```bash
   docker compose up --build -d
   ```
   The one-shot `migrator` service applies the database migrations first (tables plus the seeded
   `sites` rows). `api` and `worker` start only after it exits successfully.

3. Check that it's up:
   ```bash
   docker compose ps -a        # migrator: Exited (0); postgres, redis, rabbitmq: healthy; api, worker: Up
   curl localhost:8080/health  # {"status":"healthy",...}
   ```

## Services and URLs

| Service | URL |
|---|---|
| API health | http://localhost:8080/health |
| API reference (Scalar) | http://localhost:8080/scalar |
| OpenAPI document | http://localhost:8080/openapi/v1.json |
| Web dashboard | http://localhost:8081 |
| RabbitMQ management | http://localhost:15672 (credentials from `.env`) |
| PostgreSQL (from the host) | `localhost:5434` (database, user and password from `.env`) |
| Redis (from the host) | `localhost:6381` |
| RabbitMQ AMQP (from the host) | `localhost:5673` (credentials from `.env`) |
| Test site | http://localhost:8090 (inside the compose network also as `testsite-bench:8080`, `testsite-versions:8080` and `testsite-browser:8080`, aliases with their own site rows; no extra host port) |

Inside the compose network the services keep their default ports (`postgres:5432`, `redis:6379`, `rabbitmq:5672`).

## Everyday commands

```bash
docker compose up -d --scale worker=4      # run 4 workers; /health shows "activeWorkers": 4 within seconds
docker compose logs -f worker              # follow the workers' logs
curl -X POST localhost:8080/crawls -H 'content-type: application/json' \
     -d '{"siteId":"testsite","seeds":["http://testsite:8080/pages/1"]}'   # start a crawl → 202 {"jobId":…}
curl -X POST localhost:8080/dead-letters/<taskId>/retry                    # re-queue a dead-lettered task
docker compose exec postgres psql -U scraper -d scraper   # SQL shell
docker compose down                        # stop, keep the data
docker compose down -v                     # stop and delete all data (.env stays)
```

## Tests

```bash
dotnet build
dotnet test                          # unit, model and architecture tests (four test projects); integration and browser tests need the variables below
dotnet format --verify-no-changes    # no output = OK
```

Integration tests against real infrastructure are skipped unless their variable is set; CI sets all four (with
service containers, and Chromium installed for the browser tests):

| Variable | Tests | Local value (after `docker compose up -d postgres redis rabbitmq`) |
|---|---|---|
| `SCRAPER_TEST_REDIS` | rate limiter, seen set, page budget, robots.txt cache | `localhost:6381` |
| `SCRAPER_TEST_POSTGRES` | crawl store (idempotent upserts); each test class uses a throw-away database | `Host=localhost;Port=5434;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>;Database=<POSTGRES_DB>` |
| `SCRAPER_TEST_RABBITMQ` | topology, delay tiers, redelivery, delivery limit, graceful stop | `amqp://<RABBITMQ_USER>:<RABBITMQ_PASSWORD>@localhost:5673/` |
| `SCRAPER_TEST_BROWSER` | the Playwright fetcher in a real headless Chromium, against TestSite's `/js` pages served in the test process | `1`, after installing the Chromium build of this Playwright version once: `pwsh tests/Scraper.Infrastructure.Browser.Tests/bin/Debug/net10.0/playwright.ps1 install chromium` (without PowerShell: `.playwright/node/<platform>/node .playwright/package/cli.js install chromium` in that folder) |

CI (GitHub Actions) runs the format check, build and all tests on every push, and builds the Docker images.

## Manual testing

Step-by-step checks for what is implemented so far (current: **P9, JS rendering (Artifact Hub) and 500+ pages (forum)**).
Start with a running stack ([Getting started](#getting-started)) and the [automated tests](#tests)
passing. Steps 2–5 use the SQL shell from [Everyday commands](#everyday-commands). The scripts print each check and a
final `RESULT: PASS` or `FAIL`.

**Checking P9 before P10** (in this order; the first two take seconds to minutes, the last one about 50 minutes):

| # | What | Command | Time |
|---|---|---|---|
| a | Images current, migrations applied | `docker compose up --build -d`, then step 1 | 2–5 min |
| b | Automated tests, including the headless-browser ones | [Tests](#tests) with `SCRAPER_TEST_BROWSER=1` | 1 min |
| c | Browser fetching on the local test site | step 11.1 and `scripts/demo-browser.sh` (step 11.2) | 1 min |
| d | Live content demo still passes | `scripts/demo-content.sh` (step 10) | 7 min |
| e | **The three live sites: 100+ documents each, forum 500+ pages** | `scripts/demo-live-sites.sh` (step 11.3) | about 50 min |

Steps d and e crawl real sites: check Artifact Hub's banner for an announced maintenance window first, and never run
them during one.

### 1. Migrations applied
```bash
docker compose logs migrator   # "Applying migration ..." up to FixArtifactHubReadySelector, then "Migrations applied; exiting"
```

### 2. Inspect the database
```sql
\dt                                   -- 12 tables + __EFMigrationsHistory
\d pages                              -- unique (site_id, url), FK ... ON DELETE RESTRICT
\d document_versions                  -- unique (document_id, content_hash), GIN index on concepts
select id, fetch_mode, requests_per_second, max_depth, max_pages, pagination_path_patterns, render_ready_selector from sites;   -- 7 rows: jenkins-io (1 req/s, 300 pages), jenkins-community (0.5, 600 pages, listings {/latest,/c/}), artifacthub (0.2, Browser, waits for README/cards/not-found), testsite (5), testsite-bench (200), testsite-browser (5, Browser, waits for '#links a'), testsite-versions (depth 0)
```
Crawls (step 7) fill `crawl_jobs`, `crawl_tasks`, `pages`, `page_fetches` and `links`; content pages also fill `documents`,
`document_versions`, `content_blocks`, `metrics_snapshots` or `document_rejections` (step 10).

### 3. Idempotency: the same write twice adds one row
```sql
insert into pages (id, site_id, url, first_seen_at)
values (gen_random_uuid(), 'jenkins-io', 'https://www.jenkins.io/doc/book/pipeline/jenkinsfile', now())
on conflict (site_id, url) do nothing;
-- run it again: INSERT 0 0
select count(*) from pages;           -- 1
```

### 4. Unchanged content creates no new version
```sql
insert into documents (id, page_id, kind, first_seen_at)
select gen_random_uuid(), id, 'Documentation', now() from pages limit 1;

insert into document_versions (id, document_id, version_number, content_hash, captured_at, title, site_fields)
select gen_random_uuid(), id, 1, repeat('a', 64), now(), 'Using a Jenkinsfile',
       '{"site":"jenkins-io","pageKind":"Documentation","plugins":[],"authors":[]}' from documents
on conflict (document_id, content_hash) do nothing;
-- run it again: INSERT 0 0
```

### 5. Pages are marked removed, never deleted
```sql
update pages set removed_at = now();                 -- how "removed" is recorded
delete from sites where id = 'jenkins-io';           -- ERROR: still referenced (RESTRICT)
delete from pages;                                   -- ERROR: referenced by documents
```

### 6. Re-running the migrations is a no-op
```bash
docker compose up -d migrator
docker compose logs --tail 5 migrator   # "Migrations applied", no new "Applying migration"
```

### 7. Crawl through the queue
```bash
curl -X POST localhost:8080/crawls -H 'content-type: application/json' \
     -d '{"siteId":"testsite","seeds":["http://testsite:8080/pages/1"]}'   # 202 {"jobId":"…","seedCount":1}
```
```sql
select depth, status, attempt_count, url from crawl_tasks where crawl_job_id = '<jobId>' order by depth;
-- pages/1 … pages/4 (depth 0–3, the site's depth limit), all Succeeded with 1 attempt
select status from crawl_jobs where id = '<jobId>';   -- Completed
```
`curl localhost:8080/health` shows `"queueLength"`, the tasks waiting in `crawl.tasks`. The RabbitMQ management UI
(http://localhost:15672) shows the topology: `crawl.tasks`, `crawl.retry.<tier>` and `crawl.dead`.

### 8. Fault-tolerance demos
Each script sets up its own workers (and restores 2 workers with default settings at the end):

| Script | Scenario | Expected (RESULT: PASS) |
|---|---|---|
| `scripts/demo-worker-kill.sh` | `docker kill` a worker in the middle of a task, then `docker stop` another | The killed task is redelivered (`redelivered=True`) and finished by another worker: 13/13 pages, 13 fetch rows, 0 duplicates. The stopped worker finishes and acks its task, which runs exactly once |
| `scripts/demo-timeout.sh` | A URL that hangs twice, and one that always hangs (2 s timeout) | The first succeeds within one task attempt (3 requests); the second is retried through the queue and dead-lettered after 2 attempts (8 requests), reason names the timeout |
| `scripts/demo-429.sh` | 429 with `Retry-After: 3`, twice | Requests about 3 s apart (e.g. 0.0, 3.0, 6.1 s), then 200; task `Succeeded` |
| `scripts/demo-dlq.sh` | A URL that always returns 500 (tiers 2/4/8 s, 4 attempts), then fixed | Dead-lettered in about 15 s with `gave up after 4 attempts: HTTP 500`; after `POST /dead-letters/{taskId}/retry` it succeeds |
| `scripts/benchmark-tree.sh` | 4 workers crawl the 585-page TestSite tree | 585/585 tasks, 0 duplicates, about 4.8 pages/s (TestSite allows 5 req/s) in about 2 minutes |
| `scripts/benchmark-tree.sh 1 bench` | 1 worker crawls the tree on `testsite-bench` (200 req/s, 50 ms simulated latency per page) | 585/585 tasks, 0 duplicates, about 15 pages/s (about 39 s); last line `BENCH profile=bench workers=1 …` |
| `scripts/benchmark-tree.sh 4 bench` | The same with 4 workers | 585/585 tasks, 0 duplicates, about 58 pages/s (about 10 s): about 3.9× one worker, because the rate limit no longer sets the pace |

Watch it live: `docker compose logs -f worker` (Processing / done / will retry / dead-lettered lines).

### 9. Shared rate limit: 8 workers, one site budget
Every worker fetches the same TestSite page in a loop through the full pipeline (scope → robots.txt →
shared Redis token bucket → HTTP). TestSite allows 5 req/s and logs a timestamp per request.
```bash
docker compose up -d --force-recreate testsite   # fresh request log
CRAWLER_PROBE_URL=http://testsite:8080/pages/1 docker compose up -d --scale worker=8
docker compose logs -f worker | grep Probe       # each worker: "Probe Fetched status=200 ..." (Ctrl+C to stop)
tools/check-rate.sh                              # after a minute or two (counts only the crawler's requests to testsite:8080)
```
Expected (numbers vary slightly):
```
max in any  1 s:     6 (allowed 6)
max in any 10 s:     49 (allowed 51)
average rate:        4.88 req/s (limit 5)
smallest gap:        0.188 s (nominal 0.200 s; a few ms of network jitter is normal)
RESULT:              PASS (all workers together stayed within the limit)
```
A token bucket with capacity 1 allows at most ⌊rate × W⌋ + 1 requests in any W-second window; that's what the
script checks. TestSite logs the host of each request, and the script ignores `testsite-bench:8080` (the benchmark
alias, 200 req/s), so it still passes after a benchmark run. Then:
```bash
docker compose logs --no-log-prefix testsite | grep -c ' /robots.txt '   # at most 1: cached in Redis for 24 h
docker compose up -d --scale worker=2 worker                            # without the variable: probe off
```

### 10. Content: documents, versions and rejections
Every successful HTML fetch of a site with an extractor (jenkins.io, the Jenkins community forum, TestSite's editable
pages) is cleaned, extracted with CSS selectors, validated and hashed in the same transaction as the fetch (ADR 0013).
A new content hash adds a version; unchanged content adds nothing; forum likes, views and replies go to
`metrics_snapshots` and never change the hash. Shared **concepts** (plugins, tools) are stored per version for Phase 2,
also outside the hash. A candidate that fails validation is stored in `document_rejections` with its reasons.

| Script | Scenario | Expected (RESULT: PASS) |
|---|---|---|
| `scripts/demo-versioning.sh` | TestSite's `/editable/<key>` on the `testsite-versions` alias: full crawl, edit, incremental crawls, delete, restore | Version 1 → edit → version 2 (version 1 kept) → no change → 304, still 2 versions → DELETE → 410, page marked removed (document kept) → POST → removed mark cleared, version 3. About 10 s |
| `scripts/demo-content.sh` | **Live sites** (not in CI): jenkins.io from the Pipeline book (1 req/s, budget 300 pages) and the forum from its first two `/latest` pages (0.5 req/s). Listing pages don't add depth (P9), so the forum job would page on to its 600-page budget; the demo cancels it once 40 topics are stored | jenkins.io ≥ 20 documents with table and code blocks (201 from 300 pages on 2026-11-29), forum ≥ 40 topics with likes/replies snapshots (42), forum pages by depth printed (listings at depth 0: 16, topics at depth 1: 42), no `/u/` pages, no image URLs, rejections printed with their reasons (0). About 7 minutes |

Look at the results:
```sql
select p.site_id, count(distinct d.id) as documents, count(v.id) as versions
from documents d join pages p on p.id = d.page_id join document_versions v on v.document_id = d.id group by 1;

select b.ordinal, b.block_type, b.kind, coalesce(b.text, b.caption) as text_or_caption
from document_versions v join content_blocks b on b.document_version_id = v.id
where v.title = 'Pipeline Syntax' order by b.ordinal;                       -- headings, paragraphs, code, data tables

select v.title, v.site_fields from document_versions v where v.site_fields->>'site' = 'jenkins-community' limit 3;   -- category, tags, author, accepted answer
select likes, views, replies, captured_at from metrics_snapshots order by captured_at desc limit 5;                 -- counters, outside the hash

-- Concepts link documents across sites (Phase 2): which documents mention kubernetes or the git plugin?
select v.title, v.concepts from document_versions v where v.concepts && array['kubernetes', 'plugin:git'] limit 5;

-- Rejection reasons: a broken selector after a site redesign shows up here as a jump
select r.reason, count(*) from document_rejections, unnest(reasons) r(reason) group by 1 order by 2 desc;
```

**Full vs incremental crawls** (`"mode"` in `POST /crawls`):
- **Full** (default): the seeds at depth 0, links followed up to the site's depth limit, no validators.
- **Incremental:** the seeds at depth 0 **plus every known page of the site** (removed ones too, up to the page limit) at
  the depth limit: each is fetched with `If-None-Match` / `If-Modified-Since` and not expanded. A 304 adds a fetch and no
  content; a page that disappeared answers 404/410 and gets `pages.removed_at`; a later 200 clears it. Only an
  incremental crawl notices that a page disappeared.
```bash
curl -X POST localhost:8080/crawls -H 'content-type: application/json' -d '{"siteId":"jenkins-io","mode":"Incremental"}'
```

### 11. JS rendering (Artifact Hub) and 500+ pages (forum)
Sites with `fetch_mode = 'Browser'` (`artifacthub`, and the local `testsite-browser`) are loaded in a headless Chromium
inside the worker, one rate-limit token per navigation, and the **rendered** page is processed (ADR 0015). Images, fonts
and media are blocked; robots.txt is still fetched over plain HTTP; a bot challenge is dead-lettered and never bypassed.
The forum's listing pages (`/latest?page=N`, `/c/…`) don't count as depth: they stay at depth 0 and the topics they list
are depth 1.

#### 11.1 By hand: a page whose links only exist after JavaScript runs
```bash
curl -s localhost:8090/js/1 | grep -c 'href="/js/'      # 0: TestSite's raw HTML has no links
curl -X POST localhost:8080/crawls -H 'content-type: application/json' -d '{"siteId":"testsite-browser"}'   # 202 {"jobId":"…","seedCount":1}
```
After a few seconds:
```sql
select t.depth, t.url, t.status, f.fetch_mode from crawl_tasks t join page_fetches f on f.crawl_task_id = t.id
where t.crawl_job_id = '<jobId>' order by t.depth, t.url;
-- 5 rows, all Succeeded and Browser: /js/1 (depth 0), /js/2 and /js/3 (depth 1), /js/4 and /js/5 (depth 2).
-- Plain HTTP would have stopped at /js/1: these links are added by the page's script.
```
```bash
docker compose logs --no-log-prefix testsite | grep testsite-browser | grep -c pixel.png   # 0: images are blocked
```

#### 11.2 Browser demo (local, about 40 s)
| Script | Scenario | Expected (RESULT: PASS) |
|---|---|---|
| `scripts/demo-browser.sh` | 2 workers crawl `testsite-browser` from `/js/1` (depth 2), then a page that looks like a Cloudflare challenge | Raw HTML has 0 links; the crawl fetches exactly 5 pages (depths `0:1 1:2 2:2`), all recorded as `Browser`; 0 image requests; at most 1 robots.txt request; at most 5 navigations in any second (the site's 5 req/s); the challenge task is `DeadLettered` with "Bot challenge" in its error and was requested once (no retry) |

#### 11.3 The three live sites (P9's done criteria, about 50 minutes)
| Script | Scenario | Expected (RESULT: PASS) |
|---|---|---|
| `scripts/demo-live-sites.sh` | **Live sites** (not in CI): 4 workers crawl all three sites from their seeded configuration, in parallel | **≥ 100 valid documents per site and ≥ 500 forum pages**; every Artifact Hub fetch rendered in the browser; Artifact Hub table blocks; a stars snapshot for every package; 0 bot challenges; 0 forum `/u/` pages. Prints per-site pages, documents, rejections and minutes, the forum's pages per depth, rejection reasons, the top concepts and worker memory/CPU |

What the run on 2026-11-30 gave (your numbers will differ a little, because the sites change):
```
artifacthub          145 pages fetched,  136 documents,   2 rejections, 47.5 min
jenkins-community    600 pages fetched,  551 documents,   0 rejections, 36.6 min
jenkins-io           300 pages fetched,  219 documents,  30 rejections, 23.3 min
forum pages by depth (listing pages stay at depth 0): 0: 49, 1: 551
rejection reasons:   jenkins-io: no documentation content element: 30     (the /doc/developer/ guide has another layout)
                     artifacthub: no README …: 2                         (packages whose publisher provides no README; 3 after the fix)
worker resources:    memory max 300–460 MiB per worker (median about 280), CPU max about 55–65 %, idle most of the time
```
- **Why about 50 minutes, not 12.5 / 20 / 5:** each site's rate limit is respected, but the 4 workers share one queue,
  and a worker holding an Artifact Hub task waits up to 5 s for that site's next token while forum and jenkins.io tasks
  queue behind it. So the slowest site sets the pace for everyone. **Artifact Hub crawled alone took 12.1 min** (146
  navigations at exactly 5 s apart, all succeeded first time). This is the queue's head-of-line blocking that ADR 0011
  already noted; spreading work across sites is future work. (One other Artifact Hub-only run took 27.1 min because of
  four 1–5 minute pauses in which no worker finished a page, with no errors or retries; a logged re-run didn't show them,
  so their cause isn't known.)
- That first run printed **one FAIL**: 3 packages had no stars snapshot, because the page was treated as ready before
  its star count had rendered. The ready selector was fixed (ADR 0015). The Artifact Hub-only runs afterwards gave 136
  documents, **every one with a stars snapshot**, 3 "no README (the publisher provides none)" rejections, 0 dead letters,
  and **0 new versions** on re-crawl (changing star counts don't create versions).
- If the run prints FAIL, each check line shows what it got. A live site can change; the rejection reasons show where
  (a jump in one reason means a selector broke).

Look at the results:
```sql
-- Pages fetched in the browser vs over HTTP
select f.fetch_mode, count(*) from page_fetches f group by 1;

-- Artifact Hub packages: fields from the rendered page, stars as a metric (outside the hash)
select v.title, v.site_fields->>'kind' as kind, v.site_fields->>'version' as version,
       v.site_fields->>'publisher' || '/' || (v.site_fields->>'repository') as source, v.site_fields->>'license' as license,
       (select m.stars from metrics_snapshots m where m.document_id = d.id order by m.captured_at desc limit 1) as stars
from documents d join document_versions v on v.id = d.current_version_id
where v.site_fields->>'site' = 'artifacthub' order by stars desc nulls last limit 10;

-- A README parameter table, stored as a table block
select b.caption, b.header, b.rows from content_blocks b join document_versions v on v.id = b.document_version_id
where v.title = 'buildah' and b.block_type = 'table';

-- The forum crawl's shape: listings at depth 0, topics at depth 1
select depth, case when url like '%/t/%' then 'topic' else 'listing' end as kind, count(*)
from crawl_tasks t join crawl_jobs j on j.id = t.crawl_job_id
where j.site_id = 'jenkins-community' and t.status = 'Succeeded' group by 1, 2 order by 1;
```
`POST /crawls` now accepts `{"siteId":"artifacthub"}` (it answered 400 before P9).

When you're done, clean up with `docker compose down -v`.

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
| A port is already in use | Postgres, Redis and RabbitMQ (AMQP) are published on 5434, 6381 and 5673 to avoid local instances on 5432/6379/5672. Change the mapping in `docker-compose.yml` if needed. |

## Documentation

| Where | What |
|---|---|
| [`docs/decisions/`](docs/decisions/) | Architecture decision records (ADRs 0001–0015) |
| [`docs/plans/`](docs/plans/) | Approved plan for each step, with what changed during implementation; [index and numbering](docs/plans/README.md) |
| [`docs/compliance/sites.md`](docs/compliance/sites.md) | robots.txt, terms and rate limits per site |
| [`docs/CHANGELOG.md`](docs/CHANGELOG.md) | Every notable change, newest first |
| [`CLAUDE.md`](CLAUDE.md) | Project rules, layout and conventions |
