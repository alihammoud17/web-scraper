# Distributed Web Scraper

A distributed web crawler for **Jenkins and CI/CD** content, written in C# on .NET 10. Stateless worker containers take
URLs from a shared RabbitMQ queue and crawl three real sites politely: they respect robots.txt, share one rate limit per
site, and retry failures. Each page is stored in PostgreSQL as a versioned document made of structured blocks. An API
with two roles and a Next.js web UI serve the results.

**Status:** Phase 1 is complete (tag `phase-1`, 2026-12-03). Phase 2, retrieval-augmented generation (RAG) over the
crawled content, is built and evaluated; its report, database dump and both videos are
published (2026-12-15). What is done and what isn't: [`docs/STATUS.md`](docs/STATUS.md).

**Phase 2 scope:** RAG only, no Part C track (no GraphRAG, no structured extraction), for time
([ADR 0019](docs/decisions/0019-phase-2-scope.md)).

**Start here:** the [report (PDF)](docs/report/report.pdf) explains the design and the results. The
[requirements map](#requirements-map) below links each requirement to its evidence, and [Quick start](#quick-start) runs
everything with one command.

**Videos:** Phase 1, the crawler (9:27, silent with captions): [watch or download](https://github.com/alihammoud17/web-scraper/releases/tag/phase-1-video) · Phase 2, RAG (7:10):
[watch or download](https://github.com/alihammoud17/web-scraper/releases/tag/phase-2-video).

## Contents

1. [Requirements map](#requirements-map)
2. [Target sites](#target-sites)
3. [Architecture](#architecture)
4. [Quick start](#quick-start)
5. [Services and URLs](#services-and-urls)
6. [Everyday commands](#everyday-commands)
7. [Tests](#tests)
8. [Manual testing](#manual-testing)
9. [Reproducing the results](#reproducing-the-results)
10. [Troubleshooting](#troubleshooting)
11. [Documentation](#documentation)

## Requirements map

Each requirement of the brief, how this project meets it, and where to check it. The report's Appendix A has the same
list with section references.

| Requirement | How it's met | Evidence |
|---|---|---|
| Three real sites: static, JavaScript-rendered, paginated with 500+ pages | jenkins.io over plain HTTP; Artifact Hub in a headless Chromium (Playwright); the Jenkins forum, whose listing pages don't count as depth | [Target sites](#target-sites); one live crawl fetched 600 forum pages; [`data/sample/`](data/sample/) has 182, 136 and 552 documents |
| Several workers on a shared queue | Stateless workers on a RabbitMQ quorum queue; all shared state in Redis and PostgreSQL | [Architecture](#architecture); [`docs/benchmark/`](docs/benchmark/README.md): the same crawl with 1, 2 and 4 workers |
| Fault tolerance | A task is acknowledged only after its transaction commits; writes are idempotent; delayed retry queues; a dead-letter queue with retry | Recorded demo runs: [worker kill](docs/report/evidence/demo-worker-kill.txt), [timeout](docs/report/evidence/demo-timeout.txt), [429](docs/report/evidence/demo-429.txt), [dead-letter queue](docs/report/evidence/demo-dlq.txt); [ADR 0012](docs/decisions/0012-queue-retries-fault-tolerance.md) |
| Polite crawling | robots.txt; one token bucket per site in Redis, shared by all workers; a User-Agent with a contact address | [`check-rate.txt`](docs/benchmark/check-rate.txt) (PASS); [`docs/compliance/sites.md`](docs/compliance/sites.md); [ADR 0011](docs/decisions/0011-politeness-pipeline.md) |
| JavaScript rendering | Playwright in the worker only; one browser per worker | [demo run](docs/report/evidence/demo-browser.txt); [ADR 0015](docs/decisions/0015-browser-fetching-pagination-depth.md) |
| Structured storage, versions, change detection | Blocks (headings, paragraphs, lists, tables, code) and links, a content hash per version, counters kept out of the hash as metrics snapshots, removed pages marked and never deleted | [demo run](docs/report/evidence/demo-versioning.txt); ADRs [0009](docs/decisions/0009-change-detection.md), [0010](docs/decisions/0010-content-storage-model.md), [0013](docs/decisions/0013-content-processing-pipeline.md) |
| Incremental re-crawls | Conditional requests; unchanged pages answer 304 and create no version | [`data/sample/README.md`](data/sample/README.md): 550 of 600 forum pages answered 304 |
| API with authentication, and search | JWT roles `admin` and `viewer`; PostgreSQL full-text search with snippets | [`openapi.json`](src/Scraper.Api/openapi.json); [`tests/Scraper.Api.Tests`](tests/Scraper.Api.Tests) (every endpoint × role); ADRs [0008](docs/decisions/0008-auth-jwt.md), [0016](docs/decisions/0016-full-text-search.md) |
| Web UI | Next.js: dashboard, search, document pages with a diff between versions, and an Ask page for cited answers; each main page has a "How to use this page" guide | [`docs/screenshots/`](docs/screenshots/); end-to-end tests in [`src/Scraper.Web/e2e/`](src/Scraper.Web/e2e/); [ADR 0017](docs/decisions/0017-ui-nextjs.md) |
| Benchmark with 1, 2 and 4 workers | 585 pages: 37.3 s, 17.8 s and 8.7 s (4.3× with 4 workers); where the gains stop and why | [`docs/benchmark/`](docs/benchmark/README.md) |
| Technology choices with alternatives | One decision record per choice | [`docs/decisions/`](docs/decisions/) (ADRs 0001–0022) |
| Compliance per site, sample data with licences | Dated robots.txt, terms and licence checks; content without a licence is exported as metadata and links only | [`docs/compliance/sites.md`](docs/compliance/sites.md); [`data/sample/`](data/sample/) |
| One-command start, CI | Docker Compose; GitHub Actions runs security checks first (secrets, vulnerable dependencies, CodeQL), then format, build, all tests, end-to-end tests and image builds; `main` takes pull requests only | [`docker-compose.yml`](docker-compose.yml); [`ci.yml`](.github/workflows/ci.yml); [ADR 0022](docs/decisions/0022-ci-security-gates.md); [gate tests](docs/report/evidence/ci-gates.txt) |
| Report and videos | One report for both phases, built from Markdown and Mermaid: Phase 2's architecture, chunking comparison, models and cost, evaluation, and responsible AI and governance; one video per phase | [`docs/report/report.pdf`](docs/report/report.pdf); video scripts for [Phase 1](docs/report/video-script.md) and [Phase 2](docs/report/video-script-phase-2.md) |
| RAG (Phase 2): chunks from structured content | Each new version is cut into chunks from its blocks, by heading path (and as sentence windows for comparison); tables split only between rows; forum handles kept out of the text; emails masked | [manual testing, step 18](docs/manual-testing.md#18-chunks-p16a); `ChunkingFixtureTests`; [ADR 0019](docs/decisions/0019-phase-2-scope.md) |
| RAG (Phase 2): embeddings | Each new version's chunks are embedded by a queued job after the commit (`nomic-embed-text` on Ollama), cached by (model, chunk hash), stored in pgvector with an HNSW index; every call in `model_calls`; `worker --reindex` for stored versions; an index job that gives up is a `/dlq` row like a crawl task's | [manual testing, step 19](docs/manual-testing.md#19-embedding-jobs-p16b); `IndexVersionTests`, `PostgresIndexingTests`; [ADR 0020](docs/decisions/0020-models-and-model-jobs.md) |
| RAG (Phase 2): hybrid retrieval | `GET /search/hybrid`: keyword and vector rankings over current chunks fused by reciprocal rank (k = 60), with a site filter; the question is embedded on a worker by RabbitMQ request-reply, and without a reply in time the search is keyword only, marked degraded | [manual testing, step 20](docs/manual-testing.md#20-hybrid-search-p17); `RankFusionTests`, `HybridSearchTests`, `RabbitMqQueryClientTests`; [ADR 0020](docs/decisions/0020-models-and-model-jobs.md) |
| RAG (Phase 2): cited answers | `POST /ask`: a worker retrieves excerpts (licensed documents only), refuses without a model call when none is close, and makes one chat call (Claude Haiku 5.5, no tools) over excerpts marked as untrusted; the server checks every `[n]` citation (grounded, unverified or refused) and cites the URL and licence from the database. Per-user rate limit and a daily cost cap | [manual testing, steps 21–23](docs/manual-testing.md#22-ask-a-cited-answer-p18a) (step 23: the Ask page); `CitationCheckTests`, `AnswerQuestionTests`, `AskTests`, `DocumentLicenceTests`; [`prompts/ask-v1.md`](prompts/ask-v1.md) |
| RAG (Phase 2): evaluation | 30 questions in five categories, each checked against its stored page; a script asks them through `/search/hybrid` (Recall@5 for both chunkers) and `POST /ask` (graded by hand: correctness, unsupported claims, refusals), plus 8 safety checks (planted and typed prompt injections, off-topic questions), with Haiku and a local model | [`eval/results/comparison.md`](eval/results/comparison.md); [`eval/README.md`](eval/README.md); [manual testing, step 24](docs/manual-testing.md#24-evaluation-p19) |
| RAG (Phase 2): data dump | The database as a PostgreSQL dump, without what may not be published (forum and unlicensed text, raw pages, headers, password hashes) and without embeddings; made on a copy, checked, restored into a scratch database; attached to the GitHub Release [`p20-data-dump`](https://github.com/alihammoud17/web-scraper/releases/tag/p20-data-dump) with its SHA-256 in the repository | [`data/dump/README.md`](data/dump/README.md); [captured run](docs/report/evidence/dump-db.txt); [manual testing, step 25](docs/manual-testing.md#25-database-dump-p20) |
| **Bonus:** autoscaling on queue length | An autoscaler container keeps 2–4 workers from the queue length | [demo run](docs/report/evidence/demo-autoscale.txt); [ADR 0018](docs/decisions/0018-autoscaling.md) |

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

*Current as of **P18a** (`POST /ask`: a worker retrieves, gates on distance, asks the chat model and checks the citations). The diagrams are updated with every plan that changes a
component; plans are listed in [`docs/plans/`](docs/plans/README.md).*

### What runs (Docker Compose)
```mermaid
flowchart TB
    user(["You: curl or a browser"])

    subgraph front["Entry points"]
        direction LR
        web["Web UI · :8081 · Next.js<br/>session cookie (BFF),<br/>calls the API server-side"]
        api["API · :8080 · JWT roles<br/>/auth/token · /crawls · /documents ·<br/>/search · /search/hybrid · /ask ·<br/>/pages · /dlq · /health"]
        migrator["migrator<br/>applies migrations, seeds<br/>the users, then exits"]
    end

    autoscaler["autoscaler · every 5 s<br/>queue length → 2..4 workers<br/>docker compose --scale"]
    sock[["Docker socket"]]

    subgraph state["Shared state"]
        direction LR
        mq[("RabbitMQ<br/>crawl.tasks · crawl.retry.* · crawl.dead<br/>index.tasks · index.retry.* · index.dead<br/>query.tasks · query.dead · query.reply.*")]
        redis[("Redis<br/>rate limits · seen URLs ·<br/>budgets · robots.txt cache")]
        pg[("PostgreSQL + pgvector<br/>jobs · tasks · pages · documents ·<br/>versions + search vector · blocks ·<br/>chunks · embeddings (HNSW) ·<br/>metrics · users · model_calls")]
    end

    subgraph workers["Workers × N"]
        direction LR
        worker["Worker<br/>polite fetch · extract ·<br/>validate · version · chunk<br/>+ index jobs: embed chunks<br/>+ query jobs: embed a question,<br/>or answer it with citations"]
        chromium["Headless Chromium<br/>Playwright, Browser sites only"]
        worker --- chromium
    end

    subgraph models["Models"]
        direction LR
        ollama["Ollama · CPU<br/>nomic-embed-text"]
        claude["Claude API<br/>Haiku 5.5"]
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
    worker -->|"7 ack, child tasks, index job, retries"| mq
    autoscaler -.->|"queue length"| mq
    autoscaler -.->|"status, decisions"| redis
    autoscaler -->|"scale workers"| sock
    sock -.-> workers
    api -.->|"/autoscaler reads status"| redis
    api <-.->|"query job · reply (request-reply)"| mq
    worker -.->|"embeddings (index jobs)"| ollama
    worker -.->|"answers (Phase 2 jobs)"| claude
```
The numbers follow one crawl task: the API stores and publishes it (1–2), a worker takes it (3), gets permission from
Redis (4), fetches the page (5), writes the results (6), and queues the links it found and, for a new version, its index
job (7).
- **Work** flows through RabbitMQ, **results** go to PostgreSQL, and **shared crawl state** lives in Redis. That's why any
  number of workers can run, and any of them can die without losing work.
- **The API never fetches pages:** it validates the request, stores the job and publishes the seeds. Only workers talk to
  the target sites, and only workers carry a browser.
- **Every API call except `/health` needs a token** from `POST /auth/token`; reads (documents, search, crawl progress)
  query PostgreSQL directly, and search uses its GIN-indexed `search_vector` (ADR 0016).
- **The autoscaler** (ADR 0018) reads the work queue's ready messages every 5 s and runs
  `docker compose up -d --no-recreate --scale worker=N worker` through the mounted Docker socket. It writes its status
  and decisions to Redis, where `GET /autoscaler` and the dashboard read them. The socket is root on the host: fine for
  a local demo, not for a shared host.
- **Models** (ADR 0020): only workers hold the model clients and the Anthropic key. Embeddings run on Ollama
  (`nomic-embed-text`, on the CPU), answers on Claude Haiku 5.5 (`llama3.2` on Ollama is the free fallback). Every call is
  a row in `model_calls`, the cost ledger. Each new version is cut into `chunks` (headings kept, forum handles and
  emails kept out of the text) in the same transaction, without a model call. After the commit the worker publishes an
  **index job** on its own queue (`index.tasks`, same retries and dead-letter rules as crawl tasks); a worker embeds the
  chunks that aren't cached yet and stores the vectors in `embeddings` (pgvector, HNSW, cosine; ADR 0021). The cache key
  is (model, chunk hash), so unchanged text is never embedded twice. `worker --reindex` indexes what was stored before.
  An index job that gives up lands in `/dlq` beside the crawl tasks, and each chunk has a generated full-text vector for
  hybrid search.
- **Query-time model calls run on workers too** (ADR 0020): the API publishes a **query job** (embed this question) on
  `query.tasks` with a correlation id and its own reply queue (`query.reply.<id>`, one per API instance, gone with it),
  and waits up to `ModelJobs__ReplyTimeoutSeconds`. A worker embeds the question and replies with the vector. Query jobs
  are never retried (the caller waits seconds); a failed one gets an error reply at once and lands in `/dlq` with its
  question, and a job that reaches a worker after its deadline is dropped. An **ask job** (AMQP type `ask`, same queue)
  has the worker answer the question: hybrid retrieval, a distance gate that refuses without a model call, one chat
  call over six numbered excerpts marked as untrusted (`prompts/ask-v1.md`, no tools, no thinking), then the server's citation check.
  Citations carry the URL and licence from the database (`document_licences`: CC BY-SA 4.0 for jenkins.io, the
  package's or its repository's licence for Artifact Hub, short quotes only for the forum); a chunk without a licence
  is never sent to the model. `POST /ask` publishes the ask job after its limits: a question of at most 500
  characters, 5 questions a minute per user (429 with `Retry-After`), and a daily model budget summed from `model_calls`
  (429 until 00:00 UTC). No reply in time is 504, a failed answer 502.
- **Hybrid search** (`GET /search/hybrid`) ranks the chunks of current versions twice in one SQL statement: by keyword
  (the chunk `tsvector`, any word of the question) and by meaning (cosine distance to the question's vector, an exact
  scan), 20 each, and fuses the two by reciprocal rank (k = 60). Without a reply in time it answers keyword only, marked
  `degraded`.

### How the code is organised (.NET projects)
```mermaid
flowchart BT
    domain["Scraper.Domain<br/>entities, value objects,<br/>robots.txt rules, site config"]
    app["Scraper.Application<br/>ports, PoliteFetcher, RetryPolicy,<br/>use cases, validation, concepts"]
    infra["Scraper.Infrastructure<br/>EF Core/PostgreSQL, Redis, RabbitMQ,<br/>HTTP fetcher, extractors"]
    browser["Scraper.Infrastructure.Browser<br/>Playwright fetcher"]
    ai["Scraper.Infrastructure.Ai<br/>Claude + Ollama clients"]
    contracts["Scraper.Contracts<br/>API DTOs only"]
    apihost["Scraper.Api"]
    workerhost["Scraper.Worker"]
    autoscalerhost["Scraper.Autoscaler"]

    app --> domain
    infra --> app
    browser --> app
    ai --> app
    apihost --> infra
    apihost --> contracts
    workerhost --> infra
    workerhost --> browser
    workerhost --> ai
    autoscalerhost --> infra

    webui["Scraper.Web<br/>Next.js (TypeScript), not .NET"]
    openapi[["openapi.json<br/>committed API contract"]]
    apihost -. "snapshot test" .-> openapi
    webui -. "generated types" .-> openapi
```
Arrows point to what a project depends on. **Domain and Application never reference a database, queue, browser or web
framework.** The web UI (`src/Scraper.Web`) is not a .NET project: it's a Next.js app that talks to the API over HTTP and
gets its types from the API's OpenAPI document (dotted arrows). The brief leaves the UI framework open. Blazor was the first choice (ADR 0006), but the UI was built in Next.js instead,
which keeps the API token on the server and has a far larger UI and testing ecosystem (ADR 0017 supersedes ADR 0006). Only the Worker references the browser project and the AI project, which keeps Playwright, the model SDKs and the
Anthropic key out of the API image. Application uses only the model interfaces (`Microsoft.Extensions.AI.Abstractions`). The Autoscaler uses
Infrastructure only for Redis and RabbitMQ (no browser, no database). An
architecture test (`ArchitectureTests.cs`) enforces these rules.

## Quick start

**You need** Docker with Compose v2. The .NET SDK 10.0.302 or a later 10.0 feature band (see `global.json`) is only
needed to build and test outside Docker.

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
   | `CRAWLER_PROBE_URL` | Optional; leave empty (see [manual testing, step 9](docs/manual-testing.md#9-shared-rate-limit-8-workers-one-site-budget)) |
   | `QUEUE_MAX_ATTEMPTS`, `QUEUE_RETRY_DELAYS`, `CRAWLER_ATTEMPT_TIMEOUT_SECONDS` | Optional retry tuning (defaults 5 attempts; 5 s, 30 s, 2 min, 10 min; 30 s). The demo scripts set short values themselves |
   | `AI_CHAT_PROVIDER`, `AI_CHAT_MODEL`, `AI_EMBEDDING_MODEL`, `AI_EMBEDDING_DIMENSIONS` | Models (defaults `anthropic`, `claude-haiku-5-5`, `nomic-embed-text`, 768); `AI_CHAT_PROVIDER=ollama` with `AI_CHAT_MODEL=llama3.2` is the free fallback |
   | `ANTHROPIC_API_KEY` | Claude key, given to the workers only; with `AI_CHAT_PROVIDER=ollama` the placeholder is fine |
   | `MODEL_REPLY_TIMEOUT_SECONDS` | How long the API waits for a worker's model reply (default 30) |
   | `AUTOSCALER_MIN_WORKERS`, `AUTOSCALER_MAX_WORKERS`, `AUTOSCALER_MESSAGES_PER_WORKER`, `AUTOSCALER_COOLDOWN_SECONDS`, `AUTOSCALER_SCALE_IN_DELAY_SECONDS` | Optional autoscaler limits (defaults 2, 4, 20 waiting tasks per worker, 30 s, 60 s; see [manual testing, step 16](docs/manual-testing.md#16-autoscaling-on-queue-length-p14)) |

2. Start everything:
   ```bash
   docker compose up --build -d
   ```
   The one-shot `migrator` service applies the database migrations first (tables plus the seeded
   `sites` rows) and seeds the two users. `api` and `worker` start only after it exits successfully. The `autoscaler`
   then brings the workers to 2 within about 10 s. The one-shot `ollama-pull` downloads `nomic-embed-text` (about
   0.3 GB, and `llama3.2`, about 2 GB, when it's the chat model) into the `ollama` volume on the first start.
   **Memory:** Ollama runs on the CPU (Colima has no GPU). The embedding model needs about 1 GB more, `llama3.2` about
   4 GB more: give Colima 8 GB for it (`colima stop && colima start --cpu 4 --memory 8`).

3. Check that it's up:
   ```bash
   docker compose ps -a        # migrator, ollama-pull: Exited (0); postgres, redis, rabbitmq, ollama: healthy; api, autoscaler, 2 × worker: Up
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
| Ollama (from the host) | http://localhost:11435 (`/api/tags` lists the pulled models) |
| Autoscaler | no port: `docker compose logs -f autoscaler`, `GET /autoscaler` or the dashboard's Autoscaling panel |
| Test site | http://localhost:8090 (inside the compose network also as `testsite-bench:8080`, `testsite-versions:8080` and `testsite-browser:8080`, aliases with their own site rows; no extra host port) |

Inside the compose network the services keep their default ports (`postgres:5432`, `redis:6379`, `rabbitmq:5672`,
`ollama:11434`).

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
curl -X POST localhost:8080/dlq/<id>/retry -H "authorization: Bearer $TOKEN"   # re-queue a dead-lettered task or index job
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
| `SCRAPER_TEST_OLLAMA` | smoke test: one real embedding through the worker's client (768 floats, one free ledger row); not in CI | `1`, with the compose `ollama` service up and `nomic-embed-text` pulled |
| `SCRAPER_TEST_ANTHROPIC` | smoke test: one real Claude Haiku call (under $0.0001, one paid ledger row); not in CI | `1`, plus `ANTHROPIC_API_KEY` |
| `SCRAPER_TEST_BROWSER` | the Playwright fetcher in a real headless Chromium, against TestSite's `/js` pages served in the test process | `1`, after installing the Chromium build of this Playwright version once: `pwsh tests/Scraper.Infrastructure.Browser.Tests/bin/Debug/net10.0/playwright.ps1 install chromium` (without PowerShell: `.playwright/node/<platform>/node .playwright/package/cli.js install chromium` in that folder) |

CI (GitHub Actions) runs on pushes to `main` and on pull requests. First the security checks: secrets (gitleaks),
vulnerable NuGet and npm packages, and CodeQL (C#, TypeScript, the workflows). Only if they pass: the format check, build
and all .NET tests; the web UI's lint, typecheck, unit tests, build, bundle check and generated types; the end-to-end
tests against the whole compose stack; and the Docker image builds. `main` accepts pull requests only, with every check
passing ([ADR 0022](docs/decisions/0022-ci-security-gates.md)).

## Manual testing

The full hands-on guide is [`docs/manual-testing.md`](docs/manual-testing.md): 16 steps, each with the commands, the
expected output and why it works that way. It also has the diagrams of a crawl's sequence, the database, a task's life
and the browser fetch path.

To check the core in about five minutes with the stack running ([Quick start](#quick-start)), set `TOKEN` as in
[Everyday commands](#everyday-commands), then:
```bash
curl -s -X POST localhost:8080/crawls -H "authorization: Bearer $TOKEN" -H 'content-type: application/json' \
     -d '{"siteId":"testsite","seeds":["http://testsite:8080/pages/1"]}'   # 202 {"jobId":"…","seedCount":1}
curl -s localhost:8080/crawls/<jobId> -H "authorization: Bearer $TOKEN"   # a few seconds later: "status":"Completed"
scripts/demo-worker-kill.sh    # kills a worker mid-crawl: nothing lost, nothing stored twice → RESULT: PASS
scripts/demo-versioning.sh     # edit, re-crawl, delete, restore a page: 3 versions, page marked removed → RESULT: PASS
```
Then open the web UI at http://localhost:8081 and sign in as `admin`.

## Reproducing the results

The benchmark, the sample data and the database dump come from scripts; their output is committed (the dump only as
its checksum).

| What | Command | Time | Output |
|---|---|---|---|
| Scaling benchmark: 5 interleaved rounds of 1, 2 and 4 workers on `testsite-bench`, then one politeness run (4 workers, `testsite`) and the rate proof | `scripts/benchmark-scaling.sh` (`scripts/benchmark-scaling.sh 3` for 3 rounds) | about 10 min | `docs/benchmark/`: `results.csv` (raw), `summary.csv`, `stats.csv`, `environment.txt`, `check-rate.txt`, `scaling.png` |
| Only the summary and chart, from an existing `results.csv` | `uv run scripts/benchmark-chart.py` | seconds | `docs/benchmark/summary.csv`, `scaling.png` |
| Live crawl of the three sites (4 workers, each site's own rate limit) | `scripts/demo-live-sites.sh` (look for an Artifact Hub maintenance banner first) | about 50 min | documents in the database |
| Count Artifact Hub packages with a licence (only those count toward 100) | `scripts/export-sample.sh licences` | seconds | the two counts |
| A document with several versions from TestSite | `scripts/demo-versioning.sh` | under a minute | `/editable/<key>`, 3 versions |
| Forum topics with new replies: re-crawl at least 12 h after the live crawl | an incremental `POST /crawls` for `jenkins-community` ([manual testing, step 14.3](docs/manual-testing.md#143-real-version-changes-from-the-forum-at-least-12-h-after-the-live-crawl)) | about 20 min | version 2 and a new metrics snapshot for topics that changed (the rest answer 304) |
| The export and its checks | `scripts/export-sample.sh` | seconds | `data/sample/*.json` and the PASS/FAIL checks |
| Autoscaling: scale out, drain, scale in, and scale-in under load | `scripts/demo-autoscale.sh` | about 3 min | PASS/FAIL checks; captured in `docs/report/evidence/demo-autoscale.txt` |
| The database dump, without what may not be published (works on a copy; never touches the live database) | `scripts/dump-db.sh` | about 10 s | `data/dump/scraper-phase-2.dump` (git-ignored) and its SHA-256; captured in `docs/report/evidence/dump-db.txt` |

**Prerequisites:** the stack running (`docker compose up --build -d`) with a `.env`;
[uv](https://docs.astral.sh/uv/) for the chart (it installs the pinned matplotlib 3.11.2 by itself; without uv:
`pip install matplotlib==3.11.2`, then `python3 scripts/benchmark-chart.py`). For quiet numbers, close other apps, keep
the Mac on mains power and don't use it during the benchmark. Docker Desktop's CPU and memory allocation (Settings →
Resources) limits how far scaling can go; `environment.txt` records it.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `docker compose up` stops with "required variable … is missing a value" | `.env` is missing or incomplete: see [Quick start](#quick-start). |
| The migrator logs one `fail:` line about `__EFMigrationsHistory` | Harmless: on an empty database EF looks for its history table before creating it. |
| Postgres or RabbitMQ rejects the password | Their data volume was created with an older password. Run `docker compose down -v` (deletes the data) and start again. |
| A demo script prints FAIL | Each check line shows what it got and expected. Make sure the images are current (`docker compose up --build -d`) and look at `docker compose logs worker`. |
| Browser tests fail with "Executable doesn't exist at …/ms-playwright/…" | Chromium for this Playwright version isn't installed on your machine: run the install command in the [Tests](#tests) table once. The worker image already contains it. |
| A browser crawl's tasks are dead-lettered with "Bot challenge" | The site answered with a challenge page. That's the intended stop: never bypass it; see `docs/compliance/sites.md` for the fallback rule. Restart the workers (`docker compose up -d --force-recreate worker`) before crawling that host again. |
| Artifact Hub pages time out or the site shows a banner | Check for an announced maintenance window (`docs/compliance/sites.md`) and crawl outside it. |
| Signing in to the web UI loops back to `/login` | The session cookie is `Secure`: browsers keep it on `http://localhost` but drop it on other plain-HTTP hosts (a LAN IP, a custom host name). Open the UI as `http://localhost:8081`, or put it behind HTTPS. |
| The `web` container exits with "Web UI configuration: …" | A setting is missing or too short (`SESSION_SECRET` needs 32+ characters): see [Quick start](#quick-start). The message names each problem. |
| A `--scale worker=N` count doesn't hold, or the workers change on their own | The autoscaler corrects the count within 5 s. Stop it first (`docker compose stop autoscaler`) to pin a count, and start it again with `docker compose up -d --no-deps autoscaler`. |
| The `autoscaler` container exits with "Could not read this container's compose project" | It can't reach the Docker socket. It needs `/var/run/docker.sock` mounted (as in `docker-compose.yml`) and runs as root to use it; on a host whose socket is elsewhere, adjust the mount. |
| A port is already in use | Postgres, Redis and RabbitMQ (AMQP) are published on 5434, 6381 and 5673 to avoid local instances on 5432/6379/5672. Change the mapping in `docker-compose.yml` if needed. |

## Documentation

| Where | What |
|---|---|
| [`docs/STATUS.md`](docs/STATUS.md) | What is done, what is next, and where each part is documented |
| [`docs/manual-testing.md`](docs/manual-testing.md) | Hands-on checks for every feature, with commands, expected output and diagrams |
| [`docs/decisions/`](docs/decisions/) | Architecture decision records (ADRs 0001–0022) |
| [`docs/benchmark/`](docs/benchmark/) | The scaling benchmark: results, chart, analysis |
| [`data/sample/`](data/sample/) | Sample export: cleaned documents per site as JSON, with licence notices |
| [`data/dump/`](data/dump/README.md) | The database dump: what it holds and leaves out, licences, checksum, how to restore it |
| [`docs/report/`](docs/report/) | The report (`report.md` → `report.pdf`), its diagrams, the captured demo evidence and the two video scripts |
| [`scraper.http`](scraper.http) | The API walkthrough used in the video (VS Code REST Client) |
| [`docs/plans/`](docs/plans/) | Approved plan for each step, with what changed during implementation; [index and numbering](docs/plans/README.md) |
| [`docs/compliance/sites.md`](docs/compliance/sites.md) | robots.txt, terms and rate limits per site |
| [`docs/CHANGELOG.md`](docs/CHANGELOG.md) | Every notable change, newest first |
| [`CLAUDE.md`](CLAUDE.md) | Project rules, layout and conventions |
