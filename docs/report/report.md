---
title: "Distributed Web Scraper: Phase 1 report"
subtitle: "Jenkins & CI/CD automation: jenkins.io, Artifact Hub and the Jenkins community forum"
author: "Ali Hammoud"
date: "2026-12-03"
lang: en-GB
titlepage: true
titlepage-rule-color: "335C81"
toc: true
toc-own-page: true
mainfont: "DejaVu Sans"
monofont: "DejaVu Sans Mono"
fontsize: 10pt
geometry: "margin=2.2cm"
colorlinks: true
table-use-row-colors: true
listings-disable-line-numbers: true
---

# 0 Summary

- **Repository:** <https://github.com/alihammoud17/web-scraper> (public; CI green on `main`).
- **Video (narrated, under 10 minutes):** VIDEO_LINK_PENDING
- **Built from:** this report is `docs/report/report.md` in the repository, with its diagrams as Mermaid sources in
  `docs/report/diagrams/`. `scripts/build-report.sh` turns it into this PDF. Every number below names the file it
  comes from.

The project is a distributed crawler for **Jenkins & CI/CD automation** content, written in C# on .NET 10. Stateless
worker containers take crawl tasks from one RabbitMQ queue. They share their state in Redis: per-site rate limits,
the URLs already seen, page budgets and the robots.txt cache. Every result goes into PostgreSQL. Each page is fetched
politely (robots.txt, one rate limit per site shared by all workers, retries with backoff), then cleaned and extracted
with CSS selectors into structured blocks: headings, paragraphs, lists, code and tables. It is validated and stored as
a versioned document. A message is acknowledged only after its database transaction commits, and every write is an
idempotent upsert. So a worker can be killed at any moment without losing or duplicating a task. Three real sites are
crawled: a static one (jenkins.io), a JavaScript-rendered one (Artifact Hub, through headless Chromium) and a paginated
one with 500+ pages (the Discourse forum community.jenkins.io). An API with JWT roles serves crawls, documents,
versions, the dead-letter queue and full-text search. A Next.js web UI shows them. The repository holds the
fault-tolerance demos and their captured output, a 1/2/4-worker benchmark and a sample export of 100+ documents per
site.

# 1 Theme and the three sites

**Theme: Jenkins & CI/CD automation** (ADR 0014). Jenkins is an open-source automation server. Its documentation, its
community forum and the CI/CD packages on Artifact Hub (Tekton tasks and pipelines, Argo workflow templates) cover the
same subject from three angles: the reference, the questions people ask, and reusable building blocks. Phase 2 will
run retrieval-augmented generation (RAG) over this content. So the documents are linked across sites by **concepts**:
Jenkins plugin ids (from plugins.jenkins.io links) and CI/CD tools from a fixed dictionary (maven, docker,
kubernetes, git, credentials, …). They are found by rules (`ConceptTagger`), stored per version and kept out of the
content hash (ADR 0014).

| Site | Brief requirement | What it gives | How it's fetched |
|----------------------|--------------|----------------------------------|----------------------------------|
| **A: jenkins.io** (`jenkins-io`) | Mostly static HTML | Asciidoctor pages under `/doc/` and `/blog/`: user docs, the Pipeline steps reference, blog posts, with real data **tables** and Jenkinsfile **code** | Plain HTTP, **1 req/s**, budget 300 pages |
| **B: Artifact Hub** (`artifacthub`) | JavaScript-rendered | A single-page app: the HTTP response is an empty shell. Tekton tasks and pipelines and Argo templates, each with a README, metadata and a star count | **Headless Chromium** (Playwright), **0.2 navigations/s**, search pages 1–7 seeded (search pagination is buttons, not links) |
| **C: community.jenkins.io** (`jenkins-community`) | Paginated, 500+ pages | Discourse listings (`/latest?page=N`, `/c/…`, 30 topics each) and topics `/t/…` with every post | Plain HTTP (Discourse's crawler HTML, **never the JSON API**), **0.5 req/s**, 600 pages; listings stay at depth 0, topics are depth 1 |

Sources: README "Target sites", `docs/compliance/sites.md`, ADRs 0014 and 0015.

**Pagination and depth (ADR 0015).** Counting every hop as depth meant a forum crawl with `maxDepth 1` reached one
listing and its topics: 76 pages in P8's run. Since P9, a link from a listing page to another listing page keeps the
parent's depth (`SiteConfig.ChildDepth`, driven by the site's pagination path patterns). The crawler pages through
the listings at depth 0 and takes their topics at depth 1. The P12 live crawl fetched 600 forum pages (48 listings,
552 topics) in one job (P12 plan, Changes).

**How the sites were chosen** is a compliance story; it's told in §7.

# 2 Architecture

## 2.1 What runs

![Containers, shared state and target sites (README "Architecture", current as of P11).](img/architecture.png){height=19cm}

Everything runs in Docker Compose (`docker compose up --build -d`):

- **api** (ASP.NET Core minimal API, `:8080`): issues JWTs, starts and cancels crawls (it inserts the job and its seed
  tasks, then publishes the seeds with publisher confirms), and serves the read endpoints.
- **worker × N** (.NET Worker Service): consumes `crawl.tasks`, fetches, extracts, writes. Workers are **stateless**:
  `docker compose up -d --scale worker=4` adds workers, and killing one loses nothing (§3). Each worker starts one
  headless Chromium, but only when its first browser task arrives.
- **web** (Next.js, `:8081`): the UI, which calls the API from its own server only (§5).
- **migrator** (the API image with `--migrate-only`): applies the EF Core migrations, seeds the users, then exits.
- **RabbitMQ 4** (quorum queues, a dead-letter exchange), **Redis 7** (rate limits, seen sets, budgets, robots.txt
  cache, worker heartbeats), **PostgreSQL 17** (everything else).
- **testsite**: the project's own local site for the demos and the benchmark. It has robots.txt, a 585-page tree,
  failure endpoints (`/delay`, `/flaky`, `/hang`, `/fail`), editable pages and pages whose links are added by
  JavaScript. It answers under four compose aliases, each a separate site with its own rate limit.

## 2.2 How the code is organised

![.NET projects and the dependency rule (README "How the code is organised").](img/code-layers.png){width=95%}

`Domain ← Application ← Infrastructure / Infrastructure.Browser / hosts`. Domain and Application never reference EF
Core, Npgsql, Redis, RabbitMQ, Playwright, AngleSharp or ASP.NET Core. Only the Worker references the browser project,
so the API image carries no Playwright. `ArchitectureTests.cs` enforces these rules in CI (ADR 0007).

## 2.3 A URL's life

![A URL from discovery to its outcome, taken from `ProcessCrawlTask`, `PoliteFetcher`, `RetryPolicy` and ADR 0012.](img/url-lifecycle.png){height=21cm}

Step by step, as the code does it:

1. **Discovery.** Links on a fetched page are normalised (`NormalizedUrl`: one canonical form for host case, default
   port, fragment, tracking parameters and query order). They go through four checks in order (`ProcessCrawlTask.ChooseChildrenAsync`):
   - the depth (`ChildDepth`: one level deeper, except listing → listing);
   - the site's scope, including its excluded paths (the forum's `/u/` user pages and `.rss`/`.md` alternates are
     never requested, even though robots.txt allows them);
   - the job's **seen set** in Redis;
   - a reservation against the job's **page budget** in Redis.
2. **Enqueue.** Survivors become child `crawl_tasks` **inside the parent's transaction**. Only after the commit are
   they marked seen and published to `crawl.tasks`, with publisher confirms. Marking them seen before the insert could
   leave URLs marked but never stored if the transaction rolled back (ADR 0012).
3. **Claim.** A worker takes the message (prefetch 1, manual ack) and calls `TryStart`. If the task is already
   finished, this delivery is a duplicate: its still-queued children are re-published and the message is acked (§3).
4. **robots.txt** (RFC 9309, cached 24 h in Redis): a disallowed URL is **Skipped** and never requested.
5. **Rate limit.** The worker takes a token from the site's bucket: an atomic Lua script in Redis that uses Redis's
   own clock, so all workers share one budget and one clock (ADR 0011). Then it fetches: plain HTTP, or Chromium for
   Browser sites (one token per navigation). Inside one attempt, up to 3 retries with exponential backoff and jitter
   handle short blips, honouring `Retry-After` up to 60 s. Every retry takes a token.
6. **Outcome** (`RetryPolicy`):
   - **2xx:** extract, validate, version (§4);
   - **304:** a fetch row only;
   - **404 / 410:** the page gets `removed_at`, nothing is deleted;
   - **3xx:** redirects aren't followed automatically; the target becomes a new link and goes through scope,
     robots.txt and the rate limit like any URL;
   - **retryable** (408, 429, 5xx, timeouts, network errors, a briefly unavailable database or cache) with attempts
     left: published to the `crawl.retry.<tier>` queue (5 s, 30 s, 2 min, 10 min). When its TTL expires, the message
     goes back to `crawl.tasks`;
   - **permanent** (other 4xx, too large, a bot challenge) or out of attempts (5): to `crawl.dlx` → `crawl.dead`.
     The `DeadLetterRecorder` stores a `dead_letter_entries` row, and an admin can re-queue it with
     `POST /dlq/{id}/retry`.
7. **Complete.** One transaction holds the page, fetch, links, document version or rejection, metrics and child tasks.
   After it commits, the children are published, and **only then** is the message acked.
8. **A worker killed before the ack:** the broker redelivers the task to another worker.

**Why one retry queue per delay tier (ADR 0012).** RabbitMQ only expires messages at the head of a queue. With
per-message TTLs on one delay queue, a 10-minute retry at the head would hold back a 5-second retry behind it. With one
queue per tier, every message in a queue has the same TTL, so the head is always the next one due.

# 3 Worker crash and recovery

![A worker killed mid-task, and the variant "died after the commit, before the ack" (ADR 0012).](img/worker-crash-sequence.png){width=100%}

**The rule: acknowledge only after the commit, and make every write idempotent** (ADR 0012).

- **Killed mid-task** (SIGKILL, `docker kill`): the message was never acked, so when the connection drops, RabbitMQ
  puts it back and delivers it to another worker with `redelivered = true`. `TryStart` sees a stale `InProgress` and
  restarts it (attempt 2). The site gets a second request for that page; it is rate-limited like any other request.
- **Killed after the commit, before the ack:** the redelivered task is found `Succeeded`. The child rows were
  committed with the parent, so they act as an **outbox**: the worker re-publishes the ones still `Queued`, then acks.
  Acking *before* publishing the children would lose the whole subtree on a crash.
- **No duplicates:** every write is `INSERT … ON CONFLICT` on a natural key. A fetch is unique per task, a child task
  per (job, URL), a version per (document, content hash), a metrics snapshot per task. Redoing a task changes nothing.
- **A message that keeps killing its workers** is dead-lettered after 5 deliveries: the quorum queue's
  `x-delivery-limit` is the **crash-loop guard**. Ordinary retries are counted by the application (the attempt
  number travels in the message), because a delayed retry republishes the message and resets the broker's count.
- **Graceful stop** (SIGTERM, `docker compose stop`): the worker cancels its subscription, finishes and acks the task
  in flight, then exits within 25 s (under compose's 30 s grace period).

Observed on 2026-12-03 (`docs/report/evidence/demo-worker-kill.txt`): 3 workers crawled a 13-page tree where every
page takes 2 s to answer. The worker processing a task was killed with `docker kill`. The job completed with 13/13
tasks succeeded, 13 fetch rows, 0 duplicate URLs, and the killed task restarted (attempt count ≥ 2) and was received by
another worker with `redelivered=True`. In part 2, a worker stopped with SIGTERM finished and acked its task: attempt
count 1, so it ran exactly once.

The same guarantees are integration-tested in CI against real RabbitMQ and PostgreSQL, for example:
`An_unacked_message_is_redelivered_to_another_worker_when_the_first_one_dies`,
`A_message_that_keeps_killing_its_worker_is_dead_lettered_at_the_delivery_limit`,
`A_graceful_stop_finishes_and_acks_the_in_flight_message` (`RabbitMqConsumerTests.cs`),
`Completing_the_same_task_twice_leaves_the_same_rows` (`PostgresCrawlStoreTests.cs`) and
`Completing_the_same_task_twice_stores_one_document_version_and_metrics_row` (`PostgresContentStoreTests.cs`).

# 4 Data model

![The database (README step 2, current as of P11).](img/data-model.png){width=100%}

- **Crawl state vs content (ADR 0010).** `pages` holds crawl state per (site, normalised URL). `documents` holds the
  content of a content page (1:1; listing pages have none). `document_versions` are **immutable** snapshots, unique
  per (document, content hash). `crawl_jobs` and `crawl_tasks` record each run; `page_fetches` records every fetch
  (status, headers, validators, raw body for `GET /pages/{id}/raw`).
- **Natural keys and idempotent upserts:** every table a worker writes has a unique constraint. Every write is
  `INSERT … ON CONFLICT`, never check-then-insert. Keys are Guid v7, created in the domain.
- **Structured content for Phase 2:** **one row per block** in `content_blocks` (heading, paragraph, list, code or
  table, with its ordinal), never only flattened text. List items are `text[]`, table headers and cells `jsonb`.
  Site-specific fields go in `document_versions.site_fields` (`jsonb`), written only through typed records
  (`JenkinsDocFields`, `ForumTopicFields`, `ArtifactHubPackageFields`).
- **Never delete:** a page that disappears gets `pages.removed_at`; a later 200 clears it. Every foreign key is
  `ON DELETE RESTRICT`, so an accidental delete fails instead of cascading.
- **Links** (`links`, unique per source page and target URL) and **concepts** (`document_versions.concepts`, a
  GIN-indexed `text[]`) are what Phase 2 will join on.
- **Full-text search (ADR 0016):** a weighted `tsvector` per version (title A, headings B, body C, code included),
  computed once in the same transaction as the version's blocks, with a GIN index. Search uses
  `websearch_to_tsquery`, `ts_rank` and `ts_headline` snippets.

## 4.1 Change detection and versions

![Extraction, validation and versioning inside the task's transaction (ADR 0013, `PostgresCrawlStore.WriteDocumentAsync`).](img/versioning.png){height=19cm}

- **What is hashed (ADR 0009):** a SHA-256 over the cleaned title, the typed site fields and the ordered blocks,
  normalised for whitespace. Raw HTML would change on every load (ads, timestamps, build ids) and create fake versions.
  Links, times, concepts and **volatile counters** (forum likes, views and replies; Artifact Hub stars) are never
  hashed.
- **Counters are metrics snapshots:** one `metrics_snapshots` row per task. A re-crawl adds an observation, never a
  version.
- **Versions:** a new hash gets `version_number = max + 1` under a row lock on the document. A known hash (unchanged
  content, or a revert A → B → A) reuses its version. **The newest fetch wins:** an older fetch that commits late
  records its metrics but doesn't move the current version back.
- **Incremental crawls** fetch every known page with `If-None-Match` / `If-Modified-Since`. A 304 adds a fetch row
  only; a 404/410 marks the page removed.
- **Rejections:** a candidate that fails validation is stored in `document_rejections` with every reason. A parser
  bug becomes a rejection, not a dead letter, so a good fetch is never lost.

Observed (`evidence/demo-versioning.txt`, 2026-12-03, TestSite): a full crawl gives version 1. After an edit, an
incremental crawl gives version 2 (version 1 kept). A crawl without a change answers **304** and adds no version. A
deleted page (**410**) is marked removed, and its document and versions are kept. Restored, it becomes **version 3**.
On real data, an incremental forum re-crawl 17 h after the live crawl (2026-12-03) found 2 topics with new replies;
they became version 2. 550 of 600 pages answered 304 (`data/sample/README.md`).

# 5 Technology choices

Each row is one decision with its ADR (`docs/decisions/`), and one alternative that was considered and rejected.

| Decision | Rejected alternative, and why | ADR |
|--------------------|------------------------------------------------------------|------|
| **C# / .NET 10** for API and worker | **Node.js:** the instructor's suggestion, but .NET is the stack I know and must defend alone. It also covers hosted workers with graceful shutdown, JWT, OpenAPI and migrations on one platform. The rate limit, not the runtime, sets the pace | 0001 |
| **RabbitMQ 4**, quorum queues, DLX, raw `RabbitMQ.Client` | **Redis Streams:** unacked entries need hand-written `XPENDING`/`XAUTOCLAIM` recovery and there is no built-in DLQ. (**MassTransit** was rejected too: it hides the ack mechanics this report explains, and v9 is commercial) | 0002 |
| **PostgreSQL 17** + EF Core | **MongoDB:** suits document-shaped blocks, but loses relational constraints on links and versions, and has nothing like `ts_headline` | 0003 |
| **Redis** for shared state | **Counters and locks in PostgreSQL:** row locks and round trips on the primary store for every URL; an atomic token bucket is awkward in SQL | 0004 |
| **Playwright** (worker only) | **Selenium:** a separate driver, no auto-waiting, a weaker .NET experience | 0005 |
| **Solution layout**: a separate browser project, DTO-only `Contracts` | **One Infrastructure project:** every host would carry Playwright | 0007 |
| **Self-issued JWT** with `admin`/`viewer` roles | **Keycloak:** one more container plus realm configuration, for two roles | 0008 |
| **Hash of the cleaned content**, counters as snapshots | **Hash of the raw HTML:** nearly every crawl would create a "new version" made of noise | 0009 |
| **One row per block** | **The whole block list as one `jsonb` column per version:** blocks get no stable id that Phase 2 chunks can cite, and per-block queries get awkward | 0010 |
| **Redis token bucket** shared by all workers | **A delay in each worker:** N workers would send N times the rate | 0011 |
| **One retry queue per delay tier** | **Per-message TTL on one queue:** head-of-line blocking makes short retries wait for long ones | 0012 |
| **Processing inside the completion transaction** | **A separate "process" queue:** a second topology and outbox, and a window with a fetch but no document, for no throughput gain | 0013 |
| **Theme switch** to Jenkins & CI/CD | **Keep GTA with a scraping sandbox as Site B:** not a real site, and it sidesteps the compliance work | 0014 |
| **Wait for a per-site ready selector** | **Network idle:** slow and unreliable on pages that keep polling | 0015 |
| **PostgreSQL full-text search** | **An external search engine** (Elasticsearch): another container and another copy of the data to keep in sync, for a corpus PostgreSQL searches in milliseconds | 0016 |
| **Next.js** web UI with a server-side session (BFF) | **Blazor** (ADR 0006, my own P1 choice, replaced): Interactive Server holds a SignalR circuit per tab, and its component and testing ecosystem is far smaller. The brief leaves the framework open | 0017 |

**The UI (ADR 0017).** The Next.js server signs users in with the API and keeps the JWT in an encrypted, HTTP-only
cookie (iron-session), so the token never reaches the browser. Pages are rendered on the server; mutations are Server
Actions. The dashboard polls every 5 s and shows crawls, queue length, health, active workers and dead letters, with
start, cancel and DLQ retry for admins. Search shows highlighted snippets. Document pages show highlighted code
(Shiki, on the server), tables, metrics and a block diff between versions. Viewers see no admin pages (`/crawls` is
403 for them). Types come from the API's committed OpenAPI document, which a snapshot test keeps current.

# 6 Fault tolerance and benchmark

## 6.1 Task states

![A task's life (README step 8).](img/task-states.png){width=100%}

## 6.2 The four failure scenarios

Each scenario is a script in `scripts/` that sets up its case on TestSite, checks the database and the site's request
log, and prints PASS or FAIL. The *observed* column quotes `docs/report/evidence/<script>.txt`, run on 2026-12-03 at
commit `c9de61a` (no code changes since `main`), with no crawl in progress.

| Scenario | Expected | Observed (evidence file) | Mechanism |
|--------------|---------------------------|--------------------------------|---------------------------|
| **Worker killed** mid-task (`demo-worker-kill.sh`) | No task lost, none stored twice | 13/13 tasks succeeded, 13 fetch rows, 0 duplicate URLs, killed task redelivered (`redelivered=True`, attempt ≥ 2). SIGTERM: the task ran once | Ack after commit, redelivery, idempotent upserts, children as outbox (§3) |
| **Timeout** (`demo-timeout.sh`, 2 s attempt timeout) | Short hangs retried inside one attempt; a page that always hangs is dead-lettered, not retried forever | Hangs twice then answers: Succeeded in 1 attempt, 3 requests (0.0, 4.3, 9.5 s). Always hangs: DeadLettered after 2 queue attempts × 4 timed-out tries = 8 requests, reason `TimeoutRejectedException` | Per-attempt timeout + in-attempt retries (Polly), then queue attempts, then the DLQ |
| **429 with `Retry-After: 3`** (`demo-429.sh`) | Wait at least as long as the site asks, then succeed | Requests at 0.0, 3.0, 6.0 s (429, 429, 200); task Succeeded, fetch stored with 200 | `Retry-After` honoured up to 60 s, every retry takes a token |
| **Permanent failure → DLQ → retry** (`demo-dlq.sh`, tiers 2/4/8 s, 4 attempts) | Retried with growing delays, then dead-lettered; an admin can retry it once fixed | 500 at 0.0, 2.5, 6.6, 14.6 s, then DeadLettered ("gave up after 4 attempts: HTTP 500"). `GET /dlq` lists it; retry without a token: 401; `POST /dlq/{id}/retry` as admin: 202, task Succeeded, job Completed again | Retry tier queues, `crawl.dead` recorder, admin endpoint |

**More evidence:**

- **The rate limit holds however many workers run.** In the P12 politeness run, 4 workers crawled `testsite` (5 req/s)
  for 123.7 s. `tools/check-rate.sh` counted TestSite's own log: at most 5 requests in any 1 s window (6 allowed by the
  checker), 49 in any 10 s (51 allowed), an average of 4.794 req/s, and a smallest gap of 0.194 s against a nominal
  0.200 s. Result: PASS (`docs/benchmark/check-rate.txt`).
- **The browser path** (`evidence/demo-browser.txt`): plain HTTP sees 0 links on `/js/1`. A browser crawl finds 5 pages
  (1 + 2 + 2, by depth) that exist only after rendering. All 5 fetches are recorded as Browser, 0 image requests are
  made (images are blocked), robots.txt is requested at most once, and the busiest second has 3 navigations (limit 5).
- **Bot challenges are never bypassed** (same file): a challenge page is dead-lettered after **1** request, with the
  challenge named in the error.
- **Idempotency in CI:** the integration tests named in §3 run on every push against real RabbitMQ, PostgreSQL and
  Redis service containers, plus the browser tests with Chromium (`.github/workflows/ci.yml`).
- **Graceful stop:** part 2 of `demo-worker-kill.sh` (above), and the consumer test on graceful stop named in §3.

## 6.3 Benchmark: 1, 2 and 4 workers

![Crawl time and throughput against the worker count (`docs/benchmark/scaling.png`).](../benchmark/scaling.png){width=100%}

**Method** (`docs/benchmark/README.md`). Every run crawled the same 585-page tree on `testsite-bench`: the TestSite
under its benchmark alias, with a 200 req/s limit and 50 ms of simulated latency per page. Each run used a new key, so
it had a new job, a fresh seen set and a fresh budget. There were 5 interleaved rounds of 1, 2 and 4 workers. The
workers were recreated before each run, and a warm-up crawl ran first. Time is measured from the database: the last
`page_fetches.fetched_at` minus `crawl_jobs.started_at`. Every run had 585/585 tasks succeeded and 0 duplicate URLs.

| Workers | Runs | Time (s), mean ± SD | Pages/min, mean ± SD | Speedup | Efficiency | Time per page per worker |
|---|---|---|---|---|---|---|
| 1 | 5 | 37.34 ± 0.11 | 940 ± 3 | 1.00 | 1.00 | 63.8 ms |
| 2 | 5 | 17.83 ± 0.09 | 1969 ± 10 | 2.09 | 1.05 | 60.9 ms |
| 4 | 5 | 8.73 ± 0.10 | 4023 ± 44 | 4.28 | 1.07 | 59.7 ms |
| 4 (`testsite`, 5 req/s) | 1 | 120.72 | 291 | | | 825 ms |

Source: `docs/benchmark/summary.csv`. Mean CPU of all workers: 19 / 36 / 88 % of one of the Docker VM's 4 CPUs;
PostgreSQL 7 / 8 / 7 %.

**Where the speedup flattens, and why.**

- **Up to 4 workers it doesn't flatten on `testsite-bench`.** A worker handles one task at a time, so its throughput
  is 1 / (latency + overhead). The overhead per page is 10–14 ms against 50 ms of waiting, and N workers wait in
  parallel. The overhead *shrinks* as workers are added (13.8 → 10.9 → 9.7 ms), so nothing is contended yet. Why the
  result is slightly better than linear was not measured. My hypothesis is idle vCPUs waking up when a lone worker
  leaves the VM mostly idle.
- **The rate limit binds first, and on real sites it's the only limit that matters.** On `testsite` (5 req/s =
  300 pages/min), 4 workers reach 291 pages/min, about 97 % of the limit; one worker alone could do about 940.
  Real sites run at 1, 0.5 and 0.2 req/s, so one or two workers already saturate a site. More workers help only when
  several sites are crawled at once, because each site has its own bucket. On `testsite-bench` the 200 req/s cap
  would bind at about 12 workers (an extrapolation).
- **The database doesn't limit it up to 4 workers:** PostgreSQL stays at 7–8 % CPU.
- **The machine's CPU is the next limit:** the VM has 4 CPUs. A linear projection reaches 400 % at about 17 workers,
  sharing the VM with PostgreSQL, RabbitMQ and the target site itself.
- **Browser workers would hit memory and the site's limit first** (not benchmarked; P9's measurements): about 280 MiB
  per Chromium worker (median, up to 463 MiB) against 84–99 MiB for an HTTP worker, and 13–33 requests per Artifact Hub
  navigation.

**Threats to validity** (`docs/benchmark/README.md`): everything shares one Docker VM, crawler and target included;
the latency is a constant 50 ms on small pages; the sample is 5 runs per configuration with no significance test; the
tree ramps up from 1 page; the database grew during the session (the interleaved order spreads that); background load
on macOS wasn't controlled; the browser path is argued, not measured.

# 7 Compliance per site

Full notes, with every check's date and evidence: `docs/compliance/sites.md`. The crawler identifies itself with a
User-Agent naming the project and a contact e-mail address (`Crawler__UserAgent`, set in `.env`).

| | jenkins.io | Artifact Hub | community.jenkins.io |
|------------|------------------------|------------------------|------------------------|
| **robots.txt** (re-checked 2026-12-03) | None: `/robots.txt` is 404, which RFC 9309 treats as "allow all" | `/robots.txt` returns the app's HTML page (200, `text/html`): no groups, so no rules | `User-agent: *` disallows `/admin/`, `/search`, `/session`, … ; `/t/`, `/latest`, `/c/` are allowed. Unchanged since 2026-11-29 |
| **Terms** | Linux Foundation Terms of Use (no clause on robots, scraping or AI) | LF Terms of Use (no such clause); no terms page of its own | "Terms of Service" leads to the Jenkins Code of Conduct (behaviour only) |
| **Licence** | Content **CC BY-SA 4.0** (the site's source repository); attribute and share alike | Each package's **publisher**: the package's licence, else its source repository's (hand-checked) | **None stated** (checked 2026-12-03, below) |
| **Rate** (our own; none published) | **1 req/s**: CDN-served static pages, the common courtesy rate | **0.2 navigations/s**: one navigation loads 13–33 requests, so the site sees about **6 req/s at peak** | **0.5 req/s**: a community-run Discourse instance |
| **Scope rules** | `/doc/`, `/blog/` | Tekton/Argo package and search pages; never during an announced maintenance window (banner checked first) | Never `/u/` (personal data), never the `.json` API; author handles only |

**Why these rates.** None of the sites publishes a rate limit or a `Crawl-delay`. The values are deliberately gentle
and stored per site (`SiteSeed.cs`); a model test keeps every real site at ≤ 1 req/s. Because the bucket is shared by
all workers (§6.2), adding workers never makes a site see more requests.

**Bot challenges.** A challenge page (Cloudflare "Just a moment", a captcha frame) is never bypassed. It throws
`BotChallengeException`, the task is dead-lettered and the host is refused (ADR 0015, `demo-browser.txt`).

**Licences when republishing (`data/sample/`).**

- jenkins.io: every document links its source and names CC BY-SA 4.0. `jenkins-io.json` is released under CC BY-SA
  4.0 as well (share-alike).
- Artifact Hub: only 8 of 136 packages name a licence in their metadata. For 119 more, the licence of the package's
  source repository was checked by hand on GitHub, with evidence
  (`docs/compliance/artifacthub-repository-licences.csv`; marked `licenseSource: "repository"`). The remaining
  **9 packages are exported as metadata and link only**, without README text.
- **The forum: metadata and links only.** community.jenkins.io names no content licence. Its "Terms of Service" link
  goes to the Jenkins Code of Conduct, which has none either. The LF Terms of Use would license posts under CC BY 3.0,
  but they cover "Linux Foundation websites", and the forum, hosted on Discourse and run by Jenkins project admins,
  never names or links them. The check was recorded on 2026-12-03, and the decision was to treat the posts as
  unlicensed. The crawl is unaffected (robots.txt allows it and no clause forbids it), but the public export of the
  552 topics keeps titles, categories, tags, the topic author's handle, dates, versions, metrics and links, without
  post text.

## 7.1 How the sites were chosen

The project started with GTA V vehicles and updates (2026-11-23). Every candidate, from `sites.md` "Theme history":

| Site | Outcome |
|------------|--------------------------------------------------------------|
| GTA Wiki (Fandom) | **Ruled out:** its Terms of Use forbid robots, spiders and scrapers without written permission |
| GTALens | **Ruled out:** behind a Cloudflare challenge page |
| GTACars.net | Site A until 2026-11-29, then **replaced:** no terms page, so its content's licence was unknown |
| GTA BOOM | Site A for P7 (CC BY-NC-SA 4.0). Compliant; **dropped with the theme** |
| GTA5-Mods.com | Site C (no clause on automated access or AI). Compliant; **dropped with the theme** |
| Rockstar Newswire | **Ruled out:** Terms §2.3 forbid using the content as "source material for … any Generative AI Tools", which is exactly what Phase 2 does |
| Plebmasters Forge | **Ruled out:** the operator's own robots.txt section ends with `User-agent: *` / `Disallow: /`. RFC 9309's tie-break would technically let us in, but the operator's intent is a disallow |

**Why the theme changed (2026-11-29, ADR 0014):** the brief needs one JavaScript-rendered site, and no compliant
JavaScript-rendered GTA site was found. Jenkins & CI/CD automation has three real sites with permissive robots rules,
including a JavaScript-rendered one. The generic pipeline was kept (crawl core, queue, cleaner, validator, versioning,
incremental crawls); only the site-specific parts were replaced (P8).

## 7.2 The Phase 2 compliance gate

A site's content may feed Phase 2 (RAG) only if: (1) robots.txt and the terms allow crawling it, checked and dated;
(2) no clause forbids AI use or text and data mining; (3) every answer **cites the source page and its licence**, and
forum posts, which have no stated licence, are used only as short quotes with the topic's link, never republished;
(4) **nothing is used to train or fine-tune a model**; (5) personal data is minimised (forum handles only, no `/u/`
pages); (6) use stays non-commercial and academic. All three sites pass points 1–2 (re-checked 2026-12-03); points
3–6 are obligations on Phase 2.

# How the project was planned

Every step had one written plan, approved before it was built, with a `## Changes` section recording what was done
differently and why. Every decision has an ADR, and every change a CHANGELOG entry
(index: `docs/plans/README.md`).

- **M1 Foundations:** P1 planning and decisions (ADRs 0001–0009); P2 skeleton, Docker Compose, CI.
- **M2 Distributed crawl core:** P3 domain model and persistence; P4 crawl core and politeness (robots.txt, shared
  rate limit, resilient fetch); P5 queue, workers and fault tolerance (quorum queues, retry tiers, DLQ, ack after
  commit, demo scripts); P6 alignment (numbering, the benchmark site).
- **M3 Content pipeline:** P7 cleaning, extraction, validation, versioning; P8 theme switch to Jenkins & CI/CD; P9 JS
  rendering (Playwright) and pagination-aware depth.
- **M4 Serving:** P10 API with JWT roles and full-text search; P11 web UI in Next.js.
- **M5 Evaluation & delivery:** P12 benchmark and sample data; P13 this report and the video.
- **M6 Bonus:** P14 autoscaling on queue length (planned, not done).

# Limitations and next steps

- **Head-of-line blocking across sites** (ADR 0015). There is one task queue with prefetch 1. A worker holding a slow
  site's task waits for that site's token while other sites' tasks queue behind it. Measured on 2026-11-30: Artifact
  Hub took 12.1 min alone, but 47.5 min while sharing the queue with the other two sites. A queue per site, or
  skipping tasks whose site has no token, would fix it.
- **One RabbitMQ node:** quorum queues give durability, the delivery limit and at-least-once dead-lettering here, but
  no replication. A production setup would run three nodes (ADR 0012).
- **Queue-level retry delays aren't jittered** (fixed tiers); the shared rate limiter and the in-attempt jitter cover
  what jitter would protect (ADR 0012).
- **Browser cost not benchmarked:** the benchmark is HTTP only; the Chromium figures come from P9's measurements.
- **3 Artifact Hub packages have a metrics snapshot without stars:** their rendered pages have no star control
  (`data/sample/README.md`).
- **Licences limit the export:** 9 Artifact Hub packages and every forum topic are exported as metadata and links only
  (§7).
- **Counters of unchanged forum topics** are refreshed only by a full crawl: a 304 carries no body, so an incremental
  crawl takes no new snapshot.
- **Autoscaling** on queue length (the bonus, P14) is not done.

# Appendix A: Brief coverage checklist

One row per graded area and deliverable: where it is shown and what backs it up. Video times are the planned segment
times (`docs/report/video-script.md`); VIDEO_TIMES_PENDING marks them until the recording is checked.

| Requirement | Report | Video | Evidence in the repository |
|------------------|--------|--------|----------------------------------------|
| Three real sites: static, JavaScript-rendered, paginated 500+ pages | §1 | 0:00, 1:30 | README "Target sites"; P12 live crawl: 600 forum pages (P12 plan, Changes); `data/sample/` (182 / 136 / 552 documents) |
| Distributed workers on a shared queue; scale up | §2.1, §6.3 | 1:30 | `docker compose up -d --scale worker=4`; `docs/benchmark/` |
| A URL's life, retries and the DLQ | §2.3 | 3:00 | `url-lifecycle.mmd`; `ProcessCrawlTask.cs`, `RetryPolicy.cs`; ADR 0012 |
| Worker crash: nothing lost, nothing duplicated | §3 | 3:00 | `evidence/demo-worker-kill.txt`; `RabbitMqConsumerTests.cs`, `PostgresCrawlStoreTests.cs` (CI) |
| Timeout, 429, permanent failure → DLQ → retry | §6.2 | 3:00 | `evidence/demo-timeout.txt`, `demo-429.txt`, `demo-dlq.txt` |
| Politeness: robots.txt, shared rate limit, User-Agent with contact | §2.3, §6.2, §7 | 1:30 | `docs/benchmark/check-rate.txt` (PASS); `docs/compliance/sites.md`; ADR 0011 |
| JavaScript rendering | §1, §6.2 | 1:30 | `evidence/demo-browser.txt`; ADR 0015 |
| Structured storage, versions, change detection, removed pages | §4 | 6:00 | `evidence/demo-versioning.txt`; `data/sample/README.md` (forum topics with version 2); ADRs 0009, 0010, 0013 |
| Incremental re-crawl | §4.1 | 6:00 | `data/sample/README.md` (550 of 600 pages answered 304) |
| API with roles, search | §4, §5 | 7:30 | `tests/Scraper.Api.Tests` (auth × role matrix); ADRs 0008, 0016 |
| Web UI | §5 | 7:30 | `docs/screenshots/`; Playwright E2E in CI (`src/Scraper.Web/e2e/`); ADR 0017 |
| Technology choices with alternatives | §5 | n/a | ADRs 0001–0017 |
| Benchmark: 1/2/4 workers, where it flattens, why | §6.3 | 9:00 | `docs/benchmark/README.md`, `summary.csv`, `scaling.png` |
| Compliance per site; how the sites were chosen | §7 | n/a | `docs/compliance/sites.md` (dated checks, theme history, Phase 2 gate) |
| Sample data with licences | §7 | n/a | `data/sample/*.json`, `data/sample/README.md` |
| Repository link, CI passing | §0 | 0:00 | <https://github.com/alihammoud17/web-scraper>, `.github/workflows/ci.yml` |
| One-command start | §2.1 | 0:30 | README "Getting started"; `docker-compose.yml` |
| Report (PDF) | this file | n/a | `docs/report/report.pdf`, built by `scripts/build-report.sh` |
| Narrated video, at most 10 minutes | §0 | all | VIDEO_LINK_PENDING; `docs/report/video-script.md` |
| **Bonus:** autoscaling on queue length | Limitations | n/a | **Not done** (P14) |
