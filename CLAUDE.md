# CLAUDE.md: context for future sessions

## Project
Individual, graded **Distributed Web Scraper**. **Phase 1 is complete** (P1–P14, tag `phase-1`, 2026-12-03); Phase 2 (plain RAG, no Part C track; ADR 0019) is in progress. Every decision must be defensible in a
report and a narrated video: keep it simple, explain choices, and add nothing that wasn't asked for.

Theme: **Jenkins & CI/CD automation** (since 2026-11-29, ADR 0014; the original GTA theme had no compliant JS-rendered
site, see `docs/compliance/sites.md` "Theme history"). Documents are linked across sites by **concepts** (plugin ids,
tools such as maven, docker, kubernetes), stored per version and not hashed (Phase 2 joins on them).

| Site | Requirement | Target | Notes |
|---|---|---|---|
| A `jenkins-io` | Mostly static HTML | jenkins.io (`/doc/`, `/blog/`) | Asciidoctor HTML: docs, the Pipeline steps reference, blog posts; real data **tables** (extra content type) and Jenkinsfile code. No robots.txt (404). Content CC BY-SA 4.0 |
| B `artifacthub` | JS-rendered | Artifact Hub (`/packages`) | SPA: Tekton tasks and pipelines, Argo templates, rendered with Playwright (one token per navigation, 0.2 req/s; search pages 1–7 seeded). Package READMEs belong to their publishers |
| C `jenkins-community` | Paginated, 500+ pages | community.jenkins.io (Discourse) | `/latest?page=N` and `/c/…` listings (pagination: they stay at depth 0) plus topics `/t/…` (depth 1), 600 pages; plain crawler HTML, never the `.json` API. Posts: no licence stated (checked 2026-12-03), so the public export has metadata and links only; author handles only |

Compliance notes per site: `docs/compliance/sites.md` (never crawl the forum's user pages `/u/` or use its JSON API,
cite source and licence, never bypass a bot challenge, never crawl Artifact Hub during an announced maintenance window),
including the **Phase 2 compliance gate**.

Stack: .NET 10 / C# 14, ASP.NET Core minimal API, Worker Service; web UI in Next.js 16 (TypeScript, Node 26, pnpm;
P11, replacing the never-built Blazor app chosen in P1; the brief leaves the framework open; ADR 0017 supersedes ADR 0006), RabbitMQ 4 (quorum queues + DLX) via raw `RabbitMQ.Client` 7 (no MassTransit), Redis,
PostgreSQL 17 + EF Core (Npgsql; image `pgvector/pgvector:pg17`, the `vector` extension since P15b), Microsoft.Playwright (worker only), AngleSharp, xUnit (plain
asserts, **no FluentAssertions**), GitHub Actions. Auth (P10, ADR 0008): API-issued JWT with `admin` /
`viewer` roles, users seeded (PBKDF2 hashes) by the migrator from env vars. Search (P10, ADR 0016): PostgreSQL `tsvector`
on `document_versions` (GIN), computed once per version by the store.

## Engineering rules
- Build the simplest thing that meets the requirement. No speculative features.
- No new abstraction (interface, base class, factory, generic) unless there are 2+ real implementations today,
  or the dependency rule needs a port (Application → Infrastructure). A test fake counts as an implementation.
- Don't add patterns (Repository over EF Core, Mediator, Specification, Strategy) unless I ask.
- Don't add NuGet packages without asking.
- Prefer editing existing files over creating new ones (one type per file still applies; plans, ADRs and migrations
  are always new files).
- No config options, flags, or extension points "for later".
- If you think something more elaborate is warranted, propose it in one line and wait. Don't build it.

## Dependency rule (enforced by tests/Scraper.Application.Tests/ArchitectureTests.cs)
`Domain ← Application ← Infrastructure / Infrastructure.Browser / hosts`
- Domain and Application never reference EF Core, Npgsql, Redis, RabbitMQ, Playwright,
  AngleSharp or ASP.NET Core.
- Only the Worker references `Scraper.Infrastructure.Browser` (keeps Playwright out of the API image) and
  `Scraper.Infrastructure.Ai` (keeps the model SDKs and the Anthropic key out of it). Application may reference
  `Microsoft.Extensions.AI.Abstractions` only, never `Anthropic` or `OllamaSharp`.
- The Autoscaler references neither `Scraper.Infrastructure.Browser` nor EF Core (it uses Redis and RabbitMQ only).
- `Scraper.Contracts` = DTOs only, no dependencies, shared by Api and Web. Web never references Application.

## Layout
```
src/Scraper.Domain                  entities, value objects (NormalizedUrl, ContentHash, pages, documents, versions, chunks), RobotsTxt, document rejections, users,
                                    site fields (JenkinsDocFields, ForumTopicFields, ArtifactHubPackageFields, TestSiteFields)
src/Scraper.Application             crawl ports (IFetcher, IBrowserFetcher, …), PoliteFetcher (routes on FetchMode), RetryPolicy, crawl exceptions,
                                    use cases (ProcessCrawlTask, StartCrawl, CancelCrawl, RetryDeadLetter, RecordDeadLetter)
                                    Content/: IHtmlCleaner, IContentExtractor, IDocumentValidator + DocumentValidator, ConceptTagger (rules)
                                    Content/Chunking/ (P16a): StructureChunker, SentenceWindowChunker, DocumentChunks (both), ChunkText
                                    (limits, token estimate, email and mention masks, embedding input)
                                    Scaling/: AutoscalePolicy (pure), AutoscalerOptions, ports IAutoscalerLog, IAutoscalerStatusReader, IWorkQueueStats
                                    Search/ (P17): RankFusion (RRF, k = 60, pure), RankedChunk; IChunkRetriever (P18a port: hybrid
                                    candidates for /search/hybrid and /ask), RetrievedChunk (text, snippet, licence), Snippets (safe HTML)
                                    Ai/: IModelCallLedger, ModelPrices (unknown → null), LedgerChatClient / LedgerEmbeddingGenerator
                                    (every model call → one model_calls row), ModelJobOptions (API reply timeout),
                                    IndexVersion (P16b: embed a version's uncached chunks in batches of 32), IIndexQueue, IEmbeddingStore,
                                    IndexJobMessage, EmbeddingModel; EmbedQuery (P17: a question, search_query: prefix), IQueryEmbedder
                                    (request-reply port), QueryEmbeddingJob / QueryEmbeddingReply / QueryEmbedding
                                    P18a: AnswerQuestion (embed, retrieve, licensed only, distance gate 0.33, SourceMix, one chat call
                                    without tools or thinking, CitationCheck), AskPrompt (prompts/ask-v1.md embedded, delimited untrusted
                                    excerpts), AskJob (AMQP type "ask" on query.tasks) / AskReply / AskAnswer / AskStatus / AskCitationData,
                                    AskOptions (worker: MaxOutputTokens; API: RequestsPerMinute, MaxQuestionChars, DailyCostCapUsd),
                                    IAnswerClient (request-reply port of POST /ask)
src/Scraper.Infrastructure          EF Core (ScraperDbContext, Configurations/, migrations, snake_case), Redis, RabbitMQ; AddInfrastructure()
                                    Crawling/: HttpFetcher, Redis rate limiter (token-bucket.lua), seen set, budget, robots cache, link extractor
                                    Messaging/: RabbitMQ topology (prefixes "crawl", "index" and "query"), consumer, RabbitMqPublisher (confirmed),
                                    RabbitMqTaskQueue, RabbitMqIndexQueue, RabbitMqQueryClient (API: request-reply, a reply queue per
                                    instance, timeout → null; EmbedAsync and AskAsync); Persistence/Stores/: PostgresCrawlStore
                                    Persistence/Stores/PostgresModelCallLedger (model_calls, ON CONFLICT (id) DO NOTHING, own transaction)
                                    Persistence/Stores/PostgresEmbeddingStore (embeddings: pgvector, outside the EF model, real[]::vector);
                                    Persistence/PostgresChunkRetriever (P17's hybrid SQL + chunk text + the document_licences view);
                                    Persistence/ChunkBackfill + IndexBackfill (worker --reindex)
                                    Content/: AngleSharpHtmlCleaner, JenkinsIoExtractor, JenkinsCommunityExtractor, ArtifactHubExtractor (rendered DOM), TestSiteExtractor
                                    Scaling/: RedisAutoscalerLog (autoscaler:status, autoscaler:decisions)
                                    AddCrawlQueue() (API + worker), AddCrawler() (worker), AddAutoscalerInfrastructure() (autoscaler: Redis + RabbitMQ only)
src/Scraper.Infrastructure.Ai       P15b, ADR 0020: AddModels() (worker): AiOptions + AiOptionsValidator (names the bad Ai__* setting),
                                    IChatClient on Anthropic or Ollama, IEmbeddingGenerator on Ollama, both wrapped in the ledger; one "Models:" log line
src/Scraper.Infrastructure.Browser  Playwright: PlaywrightBrowser (one Chromium + context per worker), PlaywrightFetcher, BrowserChallenge; AddBrowserFetching() (worker)
src/Scraper.Contracts               API DTOs (HealthResponse, StartCrawl*, Token*, AutoscalerStatusResponse, Ask*)
src/Scraper.Api                     minimal API: /health (anonymous, +queueLength), POST /auth/token (anonymous), POST /crawls (admin),
                                    GET /crawls, GET /crawls/{id} (viewer), POST /crawls/{id}/cancel (admin), GET /pages/{id}/raw (viewer),
                                    GET /documents, GET /documents/{id}, GET /documents/{id}/versions[/{number}], GET /documents/{id}/metrics,
                                    GET /search, GET /search/hybrid (P17: HybridSearchQueries, IQueryEmbedder; degraded = keyword only; P19: chunker),
                                    POST /ask (P18a: AskEndpoints, DailyCost, rate limiter "ask"; 429 / 502 / 504),
                                    GET /sites, GET /autoscaler (viewer); openapi.json = the committed contract (snapshot-tested),
                                    GET /dlq, POST /dlq/{id}/retry (admin);
                                    --migrate-only (migrations + user seeding); fallback policy = signed in; Queries/ (reads), Paging
                                    Auth/: JwtSettings, TokenService, UserSeeder (PBKDF2), Policies (viewer, admin), AuthEndpoints;
                                    OpenApi/: Bearer scheme + per-operation requirement (Scalar authorizes)
src/Scraper.Worker                  CrawlTaskConsumerService, IndexJobConsumerService (index.tasks), QueryJobConsumerService (query.tasks, replies),
                                    --reindex, DeadLetterRecorderService (crawl.dead + index.dead + query.dead), HeartbeatService, FetchProbeService (off unless Crawler__ProbeUrl)
src/Scraper.Autoscaler              P14, ADR 0018: AutoscalerService (polls every 5 s), ComposeScaler (docker compose up --scale worker=N over the
                                    mounted socket), ProcessRunner; compose service "autoscaler" (socket + repo read-only at /project, no port)
src/Scraper.Web                     Next.js app (not a .NET project; own package.json, pnpm, Node 26): App Router, BFF session
                                    (iron-session cookie holds the JWT), calls the API server-side only (API_BASE_URL); P18b: /ask
                                    (askQuestion Server Action, lib/answer.ts parses the answer, components/ask/); P20: the
                                    in-app guide (components/guide/page-guide.tsx, steps in lib/guides.ts, data-guide targets,
                                    PageHeader's guide prop; localStorage per page, compact on phones); proxy.ts
                                    (route guard + CSP nonce/security headers); Server Actions for mutations, GET /bff/* for
                                    polling (TanStack Query, 5 s); server-side Shiki and snippet sanitising; types generated from
                                    openapi.json; Vitest (src/**/*.test.tsx), Playwright E2E (e2e/, against compose + TestSite); video/ (P20 part 4: the
                                    videos' browser shots, video.config.ts, `pnpm video`)
tools/Scraper.TestSite              local site: robots.txt, /pages, /tree (585 pages), failure endpoints (/delay, /flaky, /hang, /fail), /editable,
                                    /js pages (links added by script; JsPages.cs), HIT log (with host). Four sites in one container: testsite:8080
                                    (5 req/s) and the compose aliases testsite-bench:8080 (200 req/s, benchmark), testsite-versions:8080 (/editable
                                    only, versioning demo) and testsite-browser:8080 (Browser, /js, browser demo); /editable supports POST and DELETE
tools/check-rate.sh                 proves the shared rate limit from TestSite's log
scripts/                            fault-tolerance demos (worker kill, timeout, 429, DLQ), demo-versioning.sh, demo-browser.sh (TestSite),
                                    demo-autoscale.sh (P14: 2 → 4 → 2, scale-in under load); lib.sh's workers() stops the autoscaler, restore_workers starts it,
                                    demo-content.sh and demo-live-sites.sh (live sites; the latter is P9's 500+ page, 100+ documents run)
                                    + benchmark (benchmark-tree.sh [workers] [testsite|bench], timed from the database;
                                    benchmark-scaling.sh [runs] + benchmark-chart.py (uv) → docs/benchmark/), the sample
                                    export (export-sample.sh + .sql → data/sample/), build-report.sh (Docker: mermaid-cli + Pandoc → docs/report/report.pdf),
                                    dump-db.sh + .sql (P20: the database dump, redacted on a copy by document_licences → data/dump/, git-ignored),
                                    each prints PASS/FAIL; eval-ask.py (P19, uv, stdlib: check | run | summarize → eval/results/)
                                    video/ (P20 part 4): video.py (uv, Pillow: record | build), <video>.json (shots in play order),
                                    tapes/*.tape (VHS terminal shots), term.sh (off-camera tokens); → video-out/ (git-ignored)
eval/                               P19 evaluation: questions.json (30, each checked against its stored page), safety.json (8),
                                    injections/ (pages planted on TestSite), host-ollama.yml (worker on the host's Ollama: qwen
                                    is never downloaded, the run skipped without it), results/<run>/ (answers, retrieval, hand grades; 2026-12-12 Haiku and qwen, comparison.md)
tests/*                             xUnit test projects; tests/Scraper.Api.Tests = the API in memory (auth × role matrix + coverage guard,
                                    OpenAPI, every endpoint, search); its fakes replace RabbitMQ and Redis
scraper.http                        API walkthrough for the video (VS Code REST Client; passwords via {{$dotenv}})
prompts/ask-v1.md                   the /ask system prompt (P18a), compiled into Scraper.Application; Dockerfiles copy prompts/
docs/decisions                      ADRs 0001–0022 (0022: CI security gates and branch rules)
docs/report                         report of both phases (P13, Phase 2 part P20): report.md (→ report.pdf), diagrams/*.mmd → img/*.png,
                                    evidence/ (demo outputs, model costs, the dump's run), video-script.md (Phase 1), video-script-phase-2.md
docs/benchmark                      P12 scaling benchmark: raw results.csv, summary.csv, stats.csv, environment, chart, analysis
data/sample                         P12 sample export: <site>.json (blocks, links, versions, metrics, attribution) + licence notice
data/dump                           P20 database dump: README (contents, licences, SHA-256, restore); the .dump file is a GitHub Release
docs/screenshots                    web UI views (light/dark, 1440/390 px), written by SCREENSHOTS=1 pnpm e2e screenshots
docs/plans                          approved step plans (saved with /save-plan); index + numbering in docs/plans/README.md
docs/compliance/sites.md            robots.txt / terms / rate limits per site
docs/STATUS.md                      project status: what is done (per area, with plans and ADRs), what is next
docs/manual-testing.md              the hands-on checks (steps 1–16) with their diagrams; README links to it
docs/CHANGELOG.md                   every notable change, newest first
```
Package versions live only in `Directory.Packages.props` (central package management).
Framework-tied packages stay on 10.0.x. The Worker Dockerfile's Playwright image tag must equal
the `Microsoft.Playwright` version.

## Changelog rule
**Every change updates `docs/CHANGELOG.md` in the same commit**: code, database (migrations,
seed data, indexes), configuration (`.env.example`, compose, packages), CI and docs. Add a line
under `## [Unreleased]` in the right group (Added / Changed / Fixed / Removed / Database /
Configuration), saying what changed and why. When a milestone is merged, rename `Unreleased` to the
milestone heading with its date and start a new empty `Unreleased` section.

## README, status and manual-testing rule
The README is read first by a reviewer (often an AI agent): keep it short and plain. It holds the intro, a one-line
status, the **requirements map** (brief requirement → how → evidence links), sites, architecture, quick start, commands,
tests, a short **Manual testing** section (a five-minute check plus a link) and reference tables. No plan numbers (Pn,
Mx) in the README except the architecture's "current as of" line.
- **`docs/manual-testing.md`** holds the copy-paste steps a person runs to check what is implemented. **Keep it current**:
  whenever a change adds or changes something testable (an endpoint, a table, a queue, a dashboard page, a new setting
  or command), add or update the steps, their expected output and the step index in the same commit, update the
  "current as of" plan at the top, and remove steps that no longer apply.
- **`docs/STATUS.md`** holds the project status. Update it (and its date) when a plan or phase closes, and keep the
  README's one-line status and the requirements map in step with it.

## README diagrams rule
`README.md` and `docs/manual-testing.md` explain the system with **Mermaid** diagrams (rendered by GitHub; plain text, so they diff in PRs):
- **Architecture** (section "Architecture"): what runs in Docker Compose, and the .NET projects with their dependency rule.
  Its first line names the plan it's current as of (`*Current as of **Pn** …*`).
- In `docs/manual-testing.md`: the crawl sequence ("How a crawl works"), the database ER diagram (step 2), a task's life (step 8),
  and the forum's depth and the browser fetch path (step 11).

**Every plan that adds or changes a component, container, queue, table, relationship, site or flow updates the affected
diagrams in the same commit**, sets the architecture's "current as of" line to that plan, and notes it in the plan's
`## Changes`. Check that each diagram still renders (GitHub shows an error box for invalid Mermaid). Keep labels short,
and say only what the code does.

## Plan changes rule
While implementing a plan from `docs/plans/`, **record every change in that plan's `## Changes`
section at the end of the file** (create the section if it's missing), as the P3 plan does. Add a
dated entry (`- **YYYY-MM-DD: <short title>.**`) with sub-bullets for each change: what was done
differently from the approved plan or added to it (extra files, tests, renamed columns, new
decisions) and **why**, plus how it was verified. Also tick off finished steps and keep the plan's
status current (`planned` → `in-progress` → `done`) here and in `docs/plans/README.md`. New plans are named
`YYYY-MM-DD-pN-<slug>.md` (the letters in `p15a`–`p15c`, `p16a`–`p16b`, `p18a`–`p18b` belong to the fixed Phase 2 list; a
plan too big for one PR is delivered as "part 1 of 2" PRs of the same plan, never a new letter) and have a `- **Milestone:** Mx <name>` line after the date. The plan explains the *why* for that step; the
changelog lists the *what* across the project.

## Configuration rules
- **No secrets in the repo.** Settings come from environment variables only; nothing secret in `appsettings*.json`.
- **Every new setting goes in `.env.example`** (safe placeholder) and in `docker-compose.yml`
  (`${VAR:?missing}` for secrets). `.env` is git-ignored.
- Current settings: `ConnectionStrings__Postgres`, `ConnectionStrings__Redis`, `RabbitMQ__Host`,
  `RabbitMQ__Username`, `RabbitMQ__Password`, `Jwt__SigningKey`, `Seed__AdminPassword`,
  `Seed__ViewerPassword`, `Crawler__UserAgent`, `Crawler__ProbeUrl` (optional, worker), web: `API_BASE_URL`, `SESSION_SECRET`,
  and optional worker tuning `Queue__MaxAttempts`, `Queue__RetryDelays`, `Crawler__AttemptTimeoutSeconds` (also the
  browser's per-navigation deadline), optional autoscaler limits `Autoscaler__MinWorkers`, `Autoscaler__MaxWorkers`,
  `Autoscaler__MessagesPerWorker`, `Autoscaler__CooldownSeconds`, `Autoscaler__ScaleInDelaySeconds` (compose: `AUTOSCALER_*`),
  worker models `Ai__Chat__Provider` (anthropic | ollama), `Ai__Chat__Model`, `Ai__Embedding__Model`,
  `Ai__Embedding__Dimensions`, `Ai__Ollama__Url`, `Ai__Anthropic__ApiKey` (secret, worker only; compose: `AI_*`,
  `ANTHROPIC_API_KEY`), API `ModelJobs__ReplyTimeoutSeconds` (compose: `MODEL_REPLY_TIMEOUT_SECONDS`), worker `Ask__MaxOutputTokens` (compose:
  `ASK_MAX_OUTPUT_TOKENS`), API `Ask__RequestsPerMinute`, `Ask__MaxQuestionChars`, `Ask__DailyCostCapUsd` (compose:
  `ASK_REQUESTS_PER_MINUTE`, `ASK_MAX_QUESTION_CHARS`, `ASK_DAILY_COST_CAP_USD`). Tests: `SCRAPER_TEST_REDIS`, `SCRAPER_TEST_POSTGRES`, `SCRAPER_TEST_RABBITMQ`,
  `SCRAPER_TEST_BROWSER=1` (needs Chromium for the pinned Playwright version), opt-in smoke tests `SCRAPER_TEST_OLLAMA=1`
  (compose Ollama on localhost:11435) and `SCRAPER_TEST_ANTHROPIC=1` (with `ANTHROPIC_API_KEY`; one paid call).

## Phase 2 requirement (design for it now)
Phase 2 adds RAG over the crawled content. **Store structured blocks (headings, paragraphs,
lists, tables, code), links and content versions; never only flattened text.** Only sites that pass the Phase 2
compliance gate in `docs/compliance/sites.md` feed it.

## Phase 2 rules (ADRs 0019–0021)
1. **Plain RAG only:** no GraphRAG, no structured extraction (ADR 0019). Extraction stays rule-based (ADR 0013).
2. **Models:** embeddings `nomic-embed-text` on Ollama; answers Claude Haiku 5.5 `claude-haiku-5-5`; `llama3.2` (Ollama)
   is the free development fallback (ADR 0020).
3. **Ports and providers:** `IChatClient` / `IEmbeddingGenerator` (`Microsoft.Extensions.AI.Abstractions`) in
   Application; providers in `Scraper.Infrastructure.Ai`, which only the Worker references.
4. **Model calls run on a worker as queued jobs**, query time included: `/search/hybrid` and `/ask` use RabbitMQ
   request-reply with a timeout. The API never calls a model.
5. **Cost and cache:** every model call is a row in `model_calls`, the cost ledger. Embeddings are cached by
   (model, content hash).
6. **Vectors:** pgvector in the existing PostgreSQL (ADR 0021).
7. **Chunks:** author handles go in metadata, never in the text; emails are masked; only sites that pass the gate.
8. **`/ask`:** excerpts are marked as untrusted data in the prompt; the answer call has no tools; a rate limit and a
   daily cost cap.
9. **PR size:** every PR stays under about 1,000 changed lines (generated files not counted).
10. The plan list is fixed (docs/plans/README.md); split big plans into parts, never new numbers.

## Volatile-fields rule
Counters change constantly: forum **likes, views and reply counts** and Artifact Hub **stars**. Store them as
**separate metrics snapshots** and keep them **out of the content hash**, so re-crawls don't create fake versions
(ADR 0009). Concepts are derived data and stay out of the hash too.

## Persistence rules (ADR 0010)
- Every worker write is an `INSERT … ON CONFLICT` on a natural key; never check-then-insert.
- Never delete pages or content: set `pages.removed_at`. All FKs are `ON DELETE RESTRICT`.
- Site-specific fields go in `document_versions.site_fields` (jsonb) via the typed `*Fields` records only.

## Milestones and plans
**P = one plan**, numbered once across the project; **M = a milestone** grouping plans by area (scheme since
2026-11-28). Phase 1 = M1–M6 below, all done and tagged `phase-1`; Phase 2 = M7–M9, continuing the numbering from P15. Index with status and links: [`docs/plans/README.md`](docs/plans/README.md).

- **M1 Foundations**
  - [x] P1: Planning and decisions (theme, sites, stack, layout; ADRs 0001–0009)
  - [x] P2: Skeleton: solution, Docker Compose, CI, docs, health + heartbeat
- **M2 Distributed crawl core**
  - [x] P3: Domain model & persistence: entities, value objects, EF Core mapping, first real migration
  - [x] P4: Crawl core & politeness: robots.txt, seen set, shared rate limit, resilient HTTP fetch, Newswire headless check
  - [x] P5: Queue, workers & fault tolerance: RabbitMQ topology (quorum + delay tiers + DLQ), ack-after-commit consumer, idempotent stores, minimal frontier, POST /crawls, demo scripts
  - [x] P6: Alignment: P/M numbering, P5 close-out, `testsite-bench` benchmark site, compliance values
- **M3 Content pipeline**
  - [x] P7: Processing: cleaning, site extractors (content blocks), validation, change detection, versioning, removed pages (built against the GTA sites; generic parts kept)
  - [x] P8: Theme switch to Jenkins & CI/CD automation: compliance, site types, extractors, fixtures, purge migration
  - [x] P9: JS rendering (Playwright fetcher for Artifact Hub, browser sites in `POST /crawls`) and pagination-aware depth for the forum (500+ pages)
- **M4 Serving**
  - [x] P10: API: JWT roles, the brief's endpoints with their exact paths, full-text search
  - [x] P11: Web UI in Next.js (login, dashboard, search, document pages; BFF session; replaces the Blazor template)
- **M5 Evaluation & delivery**
  - [x] P12: Benchmark (1/2/4 workers) and sample data export
  - [x] P13: Report (the video is recorded after Phase 2; script in `docs/report/video-script.md`)
- **M6 Bonus**
  - [x] P14: Autoscaling on queue length (autoscaler container, Compose over the Docker socket; ADR 0018)
- **M7 RAG core** (Phase 2)
  - [x] P15a: Phase 2 decisions (ADRs 0019–0021, compliance re-check; docs only)
  - [x] P15b: pgvector and model plumbing (Ollama, Claude client, `model_calls`; the model jobs come with P16b/P17)
  - [x] P15c: Live re-crawl of the three sites (Artifact Hub's view counter blocked in the browser)
  - [x] P16a: Chunking (handles out of the text, emails masked)
  - [x] P16b: Embedding jobs (re-indexing, dead letters of both kinds, chunk `tsvector`; PRs #28–#31)
  - [x] P17: Hybrid search (`GET /search/hybrid`; query jobs by request-reply; PRs #33, #34, #35)
  - [x] P18a: `POST /ask` (citations, untrusted excerpts, rate limit, daily cost cap; three PRs: licences and retrieval,
    answer jobs, the endpoint; PRs #37, #38, #39)
  - [x] P18b: Ask page (`/ask` in the web UI; Server Action, answer rendered as text, citation links from the API; PR #54)
- **M8 Evaluation**
  - [x] P19: Evaluation (30 questions, 8 safety checks, Haiku vs qwen3.5:4b; PRs #56, #57, #58)
- **M9 Phase 2 delivery**
  - [x] P20: Report (with responsible AI and governance), data dump, videos (PRs #60–#67)
  - [ ] P21: Re-ranking (bonus)

## Commands
`dotnet build` · `dotnet test` · `dotnet format --verify-no-changes` ·
`main` takes pull requests only (ADR 0022: security gates run before the CI; never push to `main`) ·
`docker compose up --build` · `docker compose stop autoscaler && docker compose up -d --scale worker=4 worker` (pin a count) · `docker compose down -v`
Web (in `src/Scraper.Web`, Node 26 + pnpm 12.25.1): `pnpm install` · `pnpm dev` · `pnpm lint` · `pnpm typecheck` · `pnpm test` · `pnpm build` ·
`pnpm check:bundle` (after build) · `pnpm e2e` (stack running; `pnpm exec playwright install chromium` once) · `SCREENSHOTS=1 pnpm e2e screenshots`
API contract → web types: `SCRAPER_UPDATE_OPENAPI=1 dotnet test --filter OpenApiSnapshot` (rewrites `src/Scraper.Api/openapi.json`), then `pnpm gen:api`; commit both
Benchmark and export (stack running): `scripts/benchmark-scaling.sh [runs]` · `uv run scripts/benchmark-chart.py` ·
`scripts/export-sample.sh [licences | <site>…]`
Report (Docker only): `scripts/build-report.sh` (diagrams → PNG, report.md → report.pdf)
Migrations: `dotnet ef migrations add <Name> --project src/Scraper.Infrastructure --startup-project src/Scraper.Infrastructure --output-dir Persistence/Migrations`
