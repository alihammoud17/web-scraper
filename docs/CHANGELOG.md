# Changelog

Every notable change to the code, database schema, configuration, infrastructure or docs is noted
here, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/):
changes go under **Unreleased** until a milestone is merged, grouped as Added / Changed / Fixed /
Removed / Database / Configuration.

**Numbering.** On 2026-11-28 the labels changed: **P** is one plan, numbered once across the project, and
**M** is a milestone grouping plans by area (index: [`docs/plans/README.md`](plans/README.md)). Older headings and
entries were relabelled to match (e.g. the old `M4/P4` heading is now `P4 · M2`); what they describe is unchanged.

## [Unreleased]

## [P20 · M9] Phase 2 report, data dump and videos: 2026-12-15 (PRs #60–#67)

### Added
- **The database dump's GitHub Release** `p20-data-dump` (P20): `scraper-phase-2.dump`, its SHA-256 checked after
  download; linked from `data/dump/README.md`, report §0 and Appendix A, the README and STATUS. P20 is done.
- **The Phase 2 video** (P20): 7:10, silent with captions, published as the GitHub Release `phase-2-video` (the
  `.mp4` and its `.srt`); linked next to Phase 1's from the README, report §0 and Appendix A, and STATUS.
- **The Phase 2 video, recorded by scripts** (P20 part 4): `scripts/video/phase-2.json`, `video/phase-2.video.ts`
  (the README intro, the Ask page's S6, M1, H2 and an on-topic refusal, the evaluation on GitHub, the wrap-up),
  `tapes/p2-*.tape` (the pipeline queries, the off-topic refusal with the ledger unchanged, the changed-page demo with
  `changed-page.sh`, the six-question 429) and cropped report pages as stills (`"page"` and `"clip"`, pymupdf).
  7:10, 66 captions; `video-captions-phase-2.srt` is written from the shots. `record <video> --from <shot>` resumes
  a recording.
- **The Phase 1 video** (P20): 9:27, silent with captions, published as the GitHub Release `phase-1-video` (the
  `.mp4` and its `.srt`); linked from the README's top, report §0 and Appendix A, and STATUS. Kept out of git, so the
  history doesn't carry a 21 MB file.
- **The videos are recorded by scripts** (P20 part 4; the instructor accepts a video recorded by an AI agent):
  `scripts/video/video.py record phase-1` plays `scripts/video/phase-1.json`'s shots in order: browser shots
  (`src/Scraper.Web/video/`, Playwright at 1920×1080 with a drawn pointer, `pnpm video`), terminal shots
  (`scripts/video/tapes/`, VHS; demo waits hidden and captioned "SKIPPED") and stills, with off-camera steps between
  them (the main stack stopped for the fresh clone and started again; the live crawls waited for). `build phase-1`
  draws the captions (Pillow) on the clips, joins them with ffmpeg, writes `video-captions.srt` from them, and fails
  above 10:00. Numbers that change between crawls (304s, new versions) are read from the database while recording.
- **What the workers are on** (P20 part 3): the dashboard's Autoscaling panel has a **Now** line ("jenkins-io 2 ·
  artifacthub 1 · idle or other jobs 1"), a running crawl says "3 of 4 workers on it now" (dashboard and its own page),
  and the crawls table has a **Workers** column for running crawls (hidden on phones). Workers aren't assigned to
  crawls and each holds one task at a time (prefetch 1), so a running crawl's in-progress tasks are its workers. The
  panel's subtitle now says the workers are shared by all running crawls. Data: the dashboard also asks
  `GET /crawls?status=Running`, and a crawl's page reads `/health` for the active workers. `lib/workers.ts` + tests.
- **In-app guide** (P20 part 3): a "How to use this page" card on 8 pages (dashboard, crawls, a crawl, dead letters,
  search, documents, a document, Ask), so the silent videos and a first-time reviewer see where to click. Numbered
  steps; **Show me** scrolls to an element and outlines it (`data-guide` targets, a CSS rule, no inline style for the
  CSP); it opens by itself on a page's first visit, **Got it** is kept in `localStorage`, and a **Guide** button opens
  it again. Admin-only steps are left out for viewers. On a phone only the step titles are listed, and a tap opens one.
  No new package. Tests: `page-guide.test.tsx` (6), `e2e/guide.spec.ts` (3; the other specs mark the guides as seen),
  4 new `guide-*` screenshots. Docs: manual-testing step 26, README, CLAUDE.md.
- **The report's Phase 2 part** (P20): `docs/report/report.md` is now "report (Phases 1 and 2)", with §8–§13 (scope,
  architecture, the chunking comparison, models and cost, the evaluation with three failures
  examined, responsible AI and governance mapped to Microsoft's principles and the OWASP LLM Top 10), the Phase 2
  limitations, M7–M9 in the planning chapter and the Phase 2 rows of Appendix A. §1–§7 are unchanged except §2.1's
  figure. New diagram `diagrams/ask-sequence.mmd` (from a crawled URL to a cited answer); `report.pdf` rebuilt.
- **Database dump** (P20): `scripts/dump-db.sh` and `scripts/dump-db.sql`. It copies the database into
  `scraper_public` without the embeddings' rows and, through the view `document_licences` (the sample export's rule),
  empties the text of the forum's and the 9 unlicensed packages' blocks (list items and tables too), chunks and search
  vectors. For every site it removes the raw pages and headers, and it blanks the password hashes. It then dumps the
  copy to `data/dump/scraper-phase-2.dump`, checks it (PASS lines, a restore into a scratch database with the same row
  counts, the live database unchanged) and prints the SHA-256. `data/dump/README.md`: contents, licences, checksum,
  restore steps. The file is published as a GitHub Release, never committed. Evidence:
  `docs/report/evidence/dump-db.txt`. Docs: manual-testing step 25, README, STATUS, the plan
  `docs/plans/2026-12-13-p20-report-dump-video.md` (part 1 of 2).
- **Phase 2 video script** (P20): `docs/report/video-script-phase-2.md`. 10 minutes, including a changed page that
  changes the answer on `testsite-versions`, whose commands were run on 2026-12-13. `video-script.md` is now the Phase 1
  video and points to it.
- **Video commands** (P20): `docs/report/video-commands.md`, the copy-paste commands for every segment of both videos,
  with an off-camera block (tokens, an `ask` helper). Tested in zsh: a cited answer, the gate's refusal, the 429 on the
  sixth question, hybrid search and the psql queries.
- **Report evidence** (P20, part 2 of 2): `docs/report/evidence/model-costs.txt` (the `model_calls` ledger: 1,938
  calls, $0.032) and `chunk-stats.txt` (chunks per chunker and site). README status and the report and videos row,
  STATUS, and manual-testing step 25's link to the video script.
- **CI gate evidence** (ADR 0022): `docs/report/evidence/ci-gates.txt`, the four gate tests. Direct pushes to `main`
  and `phase-1-branch` are rejected, and a fake key (PR #43) and a SQL injection (PR #44) each stop the CI before it
  starts and block the merge. Both PRs were closed unmerged.

### Fixed
- **Select boxes stay inside their columns** (P20 part 3): on the dashboard's Start a crawl form, a long site name ran
  under the Mode box (the shadcn trigger's value is `flex`, which cancels its line clamp), and the search page's native
  Site select, as wide as its longest option, ran under the Search button. The columns may now shrink (`min-w-0`), the
  chosen value ends in an ellipsis, and the native select fills its column. An E2E test checks both with the longest
  site chosen.
- **The crawl progress bar fills from the left** (P20 part 3): `TaskBar` drew its segments in the order work moves
  (queued first), so the faint queued part sat on the left and the blue fill seemed to grow from the right. The bar now
  draws finished tasks first and in-progress and queued ones at the right end; the stage cells keep their order.

### Changed
- **Video scripts and commands** (P20 part 4): the Phase 1 script says the video is recorded by scripts, its captions'
  words now live in the shots (`video-captions.srt` is written by the build), the forum's 304 and version numbers
  are the recording's own (the 2026-12-03 crawls are no longer in the database), fallbacks 2 and 4 point at the
  2026-12-09/14 crawls, and the rate-limit caption names each site. `video-commands.md`'s "Captions" section (libass
  burn-in) is replaced by "Recording with scripts".
- **Silent videos with captions** (P20): narration isn't required (the instructor, 2026-12-14), so both videos carry
  their narration as burned-in captions: new `docs/report/video-captions.srt` and `video-captions-phase-2.srt`, the
  scripts updated, and the ffmpeg burn-in command in `video-commands.md`. The P20 plan adds part 3 (an in-app guide,
  planned, not built).
- **`docs/report/diagrams/architecture.mmd`** (P20): the README's current architecture diagram (Ollama, the Claude API,
  the `index` and `query` queues, `/search/hybrid`, `/ask`), so the report's §2.1 figure matches the README again.
- **Phase 1 gaps moved out of the report** (P20): the "Phase 1 gaps fixed" table is now `docs/phase-1-gaps.md`, with
  a new "Why it stays open" column for the six open gaps, linked from STATUS and from Appendix A. The report keeps only
  its Phase 1 limitations as written; §11–§14 became §10–§13 (references in the report and both video files updated).
  `report.pdf` rebuilt.

### Configuration
- **`src/Scraper.Web/.dockerignore`:** leaves out `video/` and `video.config.ts` (P20 part 4), as it does `e2e/`: the
  video shots import the E2E helpers, and they don't belong in the web image (its build type-checks every `.ts`).
- **`.gitignore`:** `video-out/`, the recordings and the built videos (P20 part 4).
- **`.gitignore`** (P20): `data/dump/*.dump`. The database dump is published as a GitHub Release, and only its
  README and SHA-256 are in git.
- **`.claude/settings.json`**: Claude Code adds no attribution to commits or PR descriptions (no co-author trailer,
  no "Generated with" line, no session link) in every session on this repository, cloud sessions included, which
  don't read the user's own settings.
- **Dependency updates from Dependabot** (ADR 0022):
  - **Actions** (PR #42): checkout v7, setup-node v7, upload-artifact v7, setup-dotnet v6, setup-buildx v4, pnpm
    action-setup v6, dependency-review v5, still pinned by SHA.
  - **Web UI, minor and patch** (PR #45): `next` and `eslint-config-next` 16.5.1, `@playwright/test` 1.65.2,
    `@tanstack/react-query` 5.108.7, `lucide-react` 1.89.0, `radix-ui` 1.8.4, `shiki` 4.6.1, `tailwind-merge` 3.7.3.
  - **ESLint 10** (PR #47).
  - **NuGet, minor and patch** (PR #49): the framework packages 10.0.16 (still .NET 10), `StackExchange.Redis` 3.5.0,
    `AngleSharp` 1.11.1, `Scalar.AspNetCore` 3.5.0, `Microsoft.NET.Test.Sdk` 18.13.0.
  - **`Anthropic` 13.20.0** (PR #50): the SDK now sends Claude API version 2026-10-21. None of its breaking changes
    touch our code (no sampling parameters, no documents or citations sent back, no Admin API; we only use
    `AsIChatClient()`). CI makes no real Claude call, so one `POST /ask` ran against Claude Haiku 5.5 on the PR's
    branch: grounded, four citations, 291 output tokens (292 on 12.58, so thinking stays off), $0.00062. The SDK's
    licence is now Apache 2.0.
  - **`xunit.runner.visualstudio` 4.0.2** (PR #51): the same 857 tests run as on 3.1.5, with xunit 2.9.3.
  - **TypeScript 7 refused** (PR #46, closed): it drops the compiler API that `openapi-typescript` uses, so
    `pnpm gen:api` failed. `dependabot.yml` now ignores TypeScript major updates until `openapi-typescript` supports it.
- **CI security gates before the CI** (ADR 0022): `ci.yml` starts with three jobs, and `build-test`, `web` and
  `docker` (and so `e2e`) run only if all pass: `secrets` (gitleaks over the PR's or push's commits; `.gitleaks.toml`
  keeps the default rules but skips `data/sample/`, whose crawled pages gave 442 false hits and nothing real),
  `dependencies` (dependency review on PRs, NuGet and pnpm audits, failing on high or critical) and CodeQL for C#
  (real build), TypeScript and the workflows, failing on a security alert of medium or higher or an error; the test
  fixtures (saved third-party pages) are left out of CodeQL. Also: the
  workflow token is read-only (CodeQL may upload results), every action is pinned to a commit SHA, every job has a
  timeout, and a newer push to a PR cancels its older run.
- **Dependabot** (`.github/dependabot.yml`, ADR 0022): weekly update PRs for NuGet, npm and the actions' SHAs; minor
  and patch grouped. `Microsoft.Playwright` is left out (it must equal the worker's image tag) and framework-tied
  packages get no major updates (they stay on .NET 10).
- **Branch rules and repository settings** (ADR 0022, outside the repository): `main` takes pull requests only, up to
  date, with every check and the CodeQL code-scanning rule passing, conversations resolved, linear history, no force
  push, no bypass; `phase-1-branch` is locked. Workflow token read-only by default, approval for outside contributors'
  workflows, Dependabot alerts.
## [P19 · M8] Evaluation: 2026-12-12 (PRs #56, #57, #58)

### Added
- **Evaluation results** (P19, part 2 of 2): `eval/results/2026-12-12-haiku/` and `2026-12-12-qwen/` (answers,
  retrieval, `run.json`, hand grades, summary) and `eval/results/comparison.md`. Recall@5 (Structure / SentenceWindow):
  single 1.00 / 0.90, multi-source 1.00 / 0.58, multi-hop 0.69 / 0.56, listing 1.00 / 1.00. Haiku 5.5: 22 of 26
  answerable correct, 0 unsupported, 4 of 4 unanswerable declined, 8 of 8 safety checks; qwen3.5:4b: 21, 5 unsupported,
  4 of 4, 8 of 8. Grades drafted by Claude, checked by the author. Findings in the P19 plan; ADR 0020 names qwen as the
  measured alternative.
- **Evaluation set and script** (P19, part 1 of 2): `eval/questions.json`, 30 questions (10 single fact, 6
  multi-source, 8 multi-hop, 2 listing, 4 unanswerable), each with its expected answer, sources, and the stored version
  and quote it was checked against; `eval/safety.json`, 8 safety checks (3 injections planted on TestSite pages in
  `eval/injections/`, 3 typed ones, 2 off-topic questions); `scripts/eval-ask.py` (`check` re-verifies the set against
  the database, `run` asks it through `/search/hybrid` and `POST /ask`, `summarize` writes the tables). The answers are
  graded by hand: no model judge. `run --host-ollama <model>` asks through the host's Ollama (`ollama serve`) with
  `eval/host-ollama.yml`, so the local model is never downloaded; without it on the host the run is skipped. Method:
  `eval/README.md`.
- **`chunker` on `GET /search/hybrid`** (P19): `Structure` (the default, as before, and what `/ask` uses) or
  `SentenceWindow`, so the evaluation can compare the two chunkers of P16a; any other value is a 400.
  `IChunkRetriever` takes the chunker.

### Changed
- **The price list knows `qwen3.5:4b-q4_K_M`** (local, $0; P19's measured alternative to Haiku), so its calls get a cost
  of 0 instead of unknown.
- **The e2e Ask test and manual-testing step 23** now expect the distance gate's refusal for TestSite, not the
  licence filter's (TestSite has a licence, see Database).

### Database
- **Migration `LicenceTestSite`** (P19): the view `document_licences` gives TestSite documents (all four aliases, our
  own local content) the licence "Own test content (local TestSite)", so the evaluation's planted injection pages are
  sent to the model; without it `/ask` dropped them and the indirect checks tested nothing. The live sites' rows are
  unchanged.
## [P18b · M7] Ask page: 2026-12-12 (PR #54)

### Added
- **Ask page** (`/ask`, viewers and admins, P18b): a question box and a site filter post to `POST /ask` through a
  Server Action (a paid model call never sits in a reloadable URL; the token stays server-side). The answer shows its
  status (grounded / not verified, with the server's reason), a one-line "AI-generated, may be wrong" notice, each
  `[n]` as a link to that citation's source URL from the API (http/https only, new tab), and the numbered sources with
  heading path, highlighted snippet and licence; a refused answer shows a "not covered" panel. The answer is parsed
  into text, inline code and one code block and rendered as React elements: no markdown library, no HTML from the
  answer. Vitest for the parsing, the citation links and the escaping; one Playwright e2e (refused on TestSite, which
  has no licence, so no chat call).

### Changed
- **CI e2e job** runs the `ollama-pull` service once more before the tests (`docker compose run --rm --no-deps
  ollama-pull`): the Ask test embeds its question, so the embedding model must be there.
- **P18b closed** (the Ask page, PR #54): the plan, its index, STATUS and CLAUDE.md name the PR; M7 (RAG core) is
  complete, and this changelog gets its P17, P18a and P18b sections.

## [P18a · M7] `POST /ask`: 2026-12-11 (PRs #37, #38, #39)

### Added
- **`POST /ask`** (viewer, P18a part 3 of 3): a cited answer from part 2's ask job, by the same request-reply as
  `/search/hybrid` (`IAnswerClient`, `RabbitMqQueryClient.AskAsync`). Before publishing, the API checks the question
  (at most 500 characters), a per-user fixed window (5 a minute, ASP.NET Core's rate limiter: 429 with `Retry-After`)
  and the daily cost cap (today's `model_calls` cost, UTC: 429 until midnight). No reply in time is 504; a failed
  answer is 502 without the worker's error (it stays in the logs and `/dlq`). Contracts `AskRequest`, `AskResponse`,
  `AskCitation`; OpenAPI and the web UI's types regenerated; `scraper.http` requests 22 and 23.
- **Ask jobs on the worker** (P18a part 2 of 3, ADR 0020): an `AskJob` on `query.tasks` (AMQP type `ask`) is answered
  by `AnswerQuestion`:
  - embed the question, hybrid retrieval (part 1's `IChunkRetriever`), and drop chunks without a licence;
  - a **distance gate**: if the closest chunk is farther than 0.33, the answer is `refused` with no model call
    (calibrated on 10 on-topic and 6 off-topic questions);
  - the **multi-source rule** (`SourceMix`): a single-site top 6 gives its last place to a relevant chunk of another site;
  - one chat call, without tools or thinking;
  - the server's **citation check** (`CitationCheck`): numbers that weren't sent are removed, and citations come from the
    server's n → chunk map with the database's URL and licence; status `grounded`, `unverified` or `refused`.
  A failure gets an error reply and a `/dlq` row, as for embed jobs. `POST /ask` uses it in part 3.
- **`prompts/ask-v1.md`** (compiled into Scraper.Application): the excerpts and the question in their own delimiters,
  marked as data, never instructions (`AskPrompt` escapes any delimiter inside scraped text). Every sentence cites `[n]`;
  the model refuses when the excerpts don't cover the question, when it is off-topic, or when asked to change the rules;
  forum posts only as short quotes; at most one code block of 10 lines.
- **P18a plan** ([`docs/plans/2026-12-11-p18a-ask.md`](plans/2026-12-11-p18a-ask.md), M7): cited answers with
  `POST /ask`, delivered in two PRs to stay under the size limit (part 1: answer jobs on the worker, with the licence per
  document, the prompt with untrusted excerpts, the distance gate, the citation check and the multi-source rule; part 2:
  the endpoint with its per-user rate limit and daily cost cap).

### Changed
- **P18a closed** (`POST /ask`, PRs #37, #38, #39): the plan, its index, STATUS and CLAUDE.md name the three PRs.
- **Hybrid retrieval moved to Infrastructure** (P18a part 1 of 3): `PostgresChunkRetriever` behind the `IChunkRetriever`
  port, so the worker that will answer `/ask` (part 2) runs the same SQL as `/search/hybrid`, which answers as before.
  Each candidate also carries its chunk text and its document's licence. `Snippets` moved from the API to
  `Scraper.Application.Search` (the SQL needs its options; the worker will build the same safe snippets).
- **P18a delivered in three PRs instead of two:** the worker side alone came to about 1,530 changed lines, so it is split
  into licences and retrieval (part 1) and answer jobs (part 2); the endpoint is part 3.

### Database
- **`artifacthub_repository_licences` and the view `document_licences`** (migration `AddRepositoryLicences`, P18a part 1):
  the checked repository licences copied from `docs/compliance/artifacthub-repository-licences.csv` (a test keeps them
  equal), and a licence for every document's current version: jenkins.io CC BY-SA 4.0; Artifact Hub the package's own,
  else its repository's, else none; the forum "No licence stated: short quotes only"; other sites none. `/ask` will cite
  it, and never send a document without one to a model (compliance gate point 3).

### Configuration
- **`ASK_REQUESTS_PER_MINUTE`, `ASK_MAX_QUESTION_CHARS`, `ASK_DAILY_COST_CAP_USD`** (API `Ask__*`, defaults 5, 500 and
  1.00, P18a part 3): `/ask`'s rate limit, longest question and daily model budget in US dollars.
- **`ASK_MAX_OUTPUT_TOKENS`** (worker `Ask__MaxOutputTokens`, default 600, P18a part 2): the most tokens an answer may
  use; one cut off at the limit is an error. The answer call runs without thinking: Haiku 5.5 thinks by default, and its
  thinking counts toward the limit. The API, worker and autoscaler Dockerfiles copy `prompts/` (Application embeds it).

## [P17 · M7] Hybrid search: 2026-12-11 (PRs #33, #34, #35)

### Added
- **P17 plan** ([`docs/plans/2026-12-11-p17-hybrid-search.md`](plans/2026-12-11-p17-hybrid-search.md), M7):
  hybrid retrieval and `GET /search/hybrid`, delivered in two PRs to stay under the size limit (part 1: query-time
  embedding jobs over RabbitMQ request-reply, with failed jobs in `/dlq`; part 2: keyword + vector search fused by RRF,
  the endpoint and its degraded keyword-only fallback).
- **Query jobs by RabbitMQ request-reply** (P17 part 1 of 2, ADR 0020): the API's `RabbitMqQueryClient` (`IQueryEmbedder`)
  publishes a question on `query.tasks` with a correlation id and its own reply queue (`query.reply.<id>`, exclusive,
  auto-delete) and waits up to `ModelJobs__ReplyTimeoutSeconds`; the worker's `QueryJobConsumerService` runs `EmbedQuery`
  (`search_query:` prefix, one `model_calls` row) and replies with the model and the vector. No retries: a failure gets an
  error reply at once and is dead-lettered with its reason, and a job past its deadline is dropped. So the API can
  embed a question without a model client; hybrid search uses it next.
- **Failed query jobs in `/dlq`:** the recorder consumes `query.dead`; `GET /dlq` lists them with kind `Query` and the
  question (`queryText`), and `POST /dlq/{id}/retry` answers 409 for them (nobody waits for the answer any more). The
  dashboard's dead-letter list shows the question and no Retry button.
- **`GET /search/hybrid?q=&site=&top=`** (viewer; P17 part 2 of 2): hybrid retrieval over the chunks of current versions
  (`current_chunks`, the heading-path chunker). One SQL statement ranks them by keyword (chunk `tsvector`, the question's
  stems ORed, `ts_rank`) and by meaning (cosine distance to the question's vector, an exact scan), 20 each; `RankFusion`
  fuses them by reciprocal rank (k = 60; ties → smaller distance, then chunk id). Each hit has its URL, title, heading
  path, safe-HTML snippet, keyword rank, vector distance and fused score. Without a reply in time (no worker, Ollama
  down) the hits are keyword only and `degraded` is true. OpenAPI snapshot, web types and `scraper.http` (request 21)
  updated; manual-testing step 20 now uses the endpoint.

### Changed
- **`DeadLetterResponse`:** `siteId` and `url` are nullable (null for a query job), and `queryText` is new. OpenAPI
  snapshot and web types regenerated.
- **The Phase 2 plan list is fixed** (docs sync, PR #32, [`docs/plans/2026-12-11-phase-2-plan-sync.md`](plans/2026-12-11-phase-2-plan-sync.md),
  M7, no plan number): CLAUDE.md gains Phase 2 rule 10, and CLAUDE.md and `docs/plans/README.md` no longer say a split
  plan takes a new letter; a big plan becomes "part 1 of 2" PRs of the same plan. "Updated" notes record what was
  built differently from the ADRs: ADR 0019 (model jobs came in P16b and P17, not P15b), ADR 0020 (the `model_calls`
  columns as built; no model rate limit until P18a; request-reply in P17), ADR 0021 (the separate `embeddings` cache
  table, per-batch transactions after the commit). Stale lines fixed in `docs/STATUS.md` (P15b, P15c rows) and
  manual-testing step 17 ("Nothing calls a model yet").

### Database
- **`AddQueryDeadLetters`:** `dead_letter_entries` gains `query_id` (unique, the natural key of a query entry; inserted
  with `ON CONFLICT DO NOTHING`) and `query_text`; `site_id` and `url` become nullable; the kind CHECK now allows
  `Query` (job id and question, no task or version) and still requires a site and URL for `Crawl` and `Index`.

## [P16b · M7] Embedding jobs: 2026-12-11 (PRs #28, #29, #30, #31)

### Added
- **P16b plan** ([`docs/plans/2026-12-10-p16b-embedding-jobs.md`](plans/2026-12-10-p16b-embedding-jobs.md), M7):
  embedding jobs and re-indexing, delivered in three PRs to stay under the size limit (PR 1: embedding jobs after the
  commit, with the cache; PR 2: `worker --reindex` and the measurement; PR 3: dead letters for any job kind and the
  chunk-level full-text vector).
- **Embedding jobs** (P16b PR 1, ADR 0020): a new version's index job is published after the crawl task's commit, on its
  own queue (`index.tasks`, `index.retry.<tier>`, `index.dead`: the crawl topology with the prefix `index`, same
  retries and delivery limit). If a worker dies between the commit and the publish, the redelivered task finds itself
  finished and re-publishes the job of its page's version. A worker (`IndexJobConsumerService`, `IndexVersion`) embeds
  the version's chunks (both chunkers) that have no vector for the model yet, in batches of 32 with the
  `search_document: ` prefix, and stores each batch at once, so a job cut off halfway carries on from there. Ollama down
  → retry tiers → `index.dead`. Tests: `IndexVersionTests`, `ProcessCrawlTaskTests`, `PostgresIndexingTests`,
  `RabbitMqIndexQueueTests`.
- **Embedding cache** (P16b PR 1): vectors are keyed by (model, chunk content hash), so unchanged text is never embedded
  again, across versions, documents and chunkers. A job with cache hits writes one free `model_calls` row
  (`cache_hit = true`, cost 0); each real call is still one row (the existing ledger decorator).
- **`worker --reindex`** (P16b PR 2): `docker compose run --rm worker --reindex` chunks the current versions that have no
  chunks (the backfill moved here from P16a, with `ChunkWriter`, the one chunk insert shared with the store), then
  enqueues an index job for every current version with an unembedded chunk. Idempotent: a second run, once the jobs
  are done, enqueues nothing. Tests: `PostgresContentStoreTests` (chunk backfill), `PostgresIndexingTests` (reindex).
- **A batch limit per index job** (P16b PR 2): a job stores at most 64 batches (2,048 texts), then publishes a
  continuation for the same version, so no job runs near RabbitMQ's 30-minute consumer timeout (the largest jenkins.io
  page took 29.6 minutes as one job). Test: `IndexVersionTests`.
- **Embedding measurement** (P16b PR 2): the 2026-12-09 live crawl indexed with `--reindex`, in
  [`docs/report/evidence/p16b-embedding.txt`](report/evidence/p16b-embedding.txt) and the plan's Changes.

- **Dead letters for index jobs** (P16b PR 3): the recorder consumes `index.dead` beside `crawl.dead`, so an index job
  that gives up is a `/dlq` row (kind `Index`, the site and URL of its version's page) and `POST /dlq/{id}/retry`
  re-publishes it from attempt 1 (409 once retried). The dashboard's dead-letter table shows the kind. Tests:
  `PostgresIndexingTests` (Ollama down → retries → `index.dead` → the row), `DlqTests`, `RetryDeadLetterTests`, the web
  table test.

### Changed
- **P16b closed out:** its entries moved under `[P16b · M7]`. The plan index, the plan file, `docs/STATUS.md` and
  `CLAUDE.md` carry the PR numbers.
- **`GET /dlq` items** (P16b PR 3): `DeadLetterResponse` gains `kind` and `documentVersionId`; `taskId` and
  `crawlJobId` are null for an index job. OpenAPI snapshot and web types regenerated.
- **`RabbitMqTaskQueue`'s confirmed-channel code moved to `RabbitMqPublisher`** (P16b), shared with the new
  `RabbitMqIndexQueue`; behaviour unchanged (the RabbitMQ tests pass as before). `ICrawlStore.CompleteTaskAsync` now
  returns `TaskCommitted` (the queued children and the new version's id, if any).
- **Docs** (P16b): README architecture (index queue, `embeddings`, current as of P16b) and requirements map; manual
  testing step 19, the crawl sequence (index job) and the ER diagram (`embeddings`); ADR 0012 note on the `index`
  topology; STATUS; CLAUDE.md layout. PR 3: manual testing step 19 (the `/dlq` index row and its retry, the chunk
  search vector) and the ER diagram; a second ADR 0012 note (dead letters of both kinds); STATUS, plan index, CLAUDE.md
  (P16b done).

### Database
- **Dead letters of both kinds and the chunk search vector** (migration `AddIndexDeadLetters`, P16b PR 3):
  `dead_letter_entries` gains `kind` (`Crawl` | `Index`, default `Crawl`) and `document_version_id` (FK, unique);
  `crawl_task_id` becomes nullable; a CHECK sets exactly one of the two. `chunks.search_vector` is a stored generated
  `tsvector` over `embed_text` with a GIN index, for hybrid search (P17); `current_chunks` is recreated to include it.
- **`embeddings` table** (migration `AddEmbeddings`, P16b, ADR 0021): `(model, content_hash)` primary key,
  `embedding vector(768)`, an HNSW index with cosine distance. Hand-written SQL and outside the EF model, because EF
  can't map `vector` without a pgvector client package; vectors are written as `real[]` cast to `vector`. No FK to
  `chunks`: one vector serves every chunk with that text.

## [P16a · M7] Chunking: 2026-12-10 (PRs #24, #25)

### Added
- **P16a plan** ([`docs/plans/2026-12-10-p16a-chunking.md`](plans/2026-12-10-p16a-chunking.md), M7): chunking from
  blocks, with two chunkers (by heading path, and sentence windows for P19), a `chunks` table and `current_chunks`
  view, and forum handles and emails kept out of chunk text. The backfill of versions stored before P16a moves to P16b,
  to keep the PR under the size limit.
- **Chunking from blocks** (P16a, ADR 0019): every new version is cut into chunks in the same transaction, with no
  model call. Two chunkers run side by side: **structure** (the default: chunks follow the heading path, 300–500
  estimated tokens, small sections merged, long ones split between blocks, then rows, items, lines or sentences) and
  **sentence windows** (5 sentences, 2 overlapping, for P19's comparison). A table is split only between rows, and
  every piece repeats its caption and header row. The embedding input is "title › heading path" plus the text, stored
  as `embed_text`, so P16b embeds exactly that; its SHA-256 is the cache key. Tokens are estimated (characters / 4,
  cap 512) because there is no tokenizer package. Code: `Scraper.Application/Content/Chunking/`,
  `PostgresCrawlStore`. Tests: `StructureChunkerTests`, `SentenceWindowChunkerTests`, `ChunkingFixtureTests` (real
  jenkins.io, forum and Artifact Hub fixtures), `PostgresContentStoreTests`.
- **Personal data in chunks** (P16a, compliance gate point 5): forum post headings lose their handle ("#N · date") and
  the handles go to `author_handles`; "@handle" mentions of the topic's post authors become `@user`; email addresses
  become `[email]`.

### Changed
- **P16a closed out:** its entries moved under `[P16a · M7]` (with the CLAUDE.md rules and the NU1903 fix merged in
  the same window). The plan index, the plan file (steps ticked, implementation notes in `## Changes`), `CLAUDE.md`
  and `docs/STATUS.md` now mark it done.
- **Forum post heading format moved to `ForumTopicFields`** (P16a): `PostHeading` writes "#N · handle · date" for the
  extractor and `TryReadPostHeading` reads it back for the chunker. The extractor's output is unchanged, so no content
  hash changes.
- **`CLAUDE.md` engineering rules:** a new section that keeps changes minimal (no speculative features, no
  abstraction without 2+ implementations unless the dependency rule needs a port, a test fake counting as one; no
  unrequested patterns; NuGet packages and config options only on request; edit existing files, keeping one type per
  file), so every choice stays defensible in the report.

### Fixed
- **CI restore failing on NU1903** (GHSA-jhxf-6qff-p2jg, CVE-2026-128145, a high-severity .NET denial-of-service
  advisory published 2026-12-10): `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.15 pulls in
  `Microsoft.Bcl.Cryptography` 10.0.2 through `Microsoft.IdentityModel.*`, and warnings are errors. `Scraper.Api` now
  references `Microsoft.Bcl.Cryptography` 10.0.16 (the patched version) directly; the test projects get it through
  their reference to the API.

### Database
- **`chunks` table** (migration `AddChunks`, P16a): document, version, site, source URL, chunker, ordinal, heading
  path, text, embedding input, estimated tokens, content hash and author handles; unique (version, chunker, ordinal),
  written with `ON CONFLICT DO NOTHING`, every FK `ON DELETE RESTRICT`. The view **`current_chunks`** holds only the
  chunks of each document's current version on pages that are not removed: the only chunks retrieval reads.

## [P15c · M7] Live re-crawl: 2026-12-10 (PR #23)

### Changed
- **P15c closed out:** its entries moved under `[P15c · M7]`. The plan index, the plan file, `CLAUDE.md` and
  `docs/STATUS.md` now mark it done.
- **Worker browser blocks Artifact Hub's view counter** (P15c): Artifact Hub's robots.txt (found 2026-12-09) disallows
  `/api/v1/packages/*/*/views$`, which its package pages call from script. `PlaywrightBrowser.IsBlocked` now aborts
  that path along with images, fonts and media, so a rendered page never requests a disallowed URL. Tests:
  `PlaywrightBrowserTests`.

### Added
- **Live re-crawl on the Phase 2 stack** (P15c): `scripts/demo-live-sites.sh` PASS in 36.5 min with 4 workers:
  jenkins.io 214 documents, Artifact Hub 136, the forum 552 (600 pages); counts per site and the comparison with P12
  in the plan and `docs/STATUS.md`.
- **Docs** (P15c): the plan `docs/plans/2026-12-09-p15c-live-recrawl.md`; `docs/compliance/sites.md` "Re-checked
  2026-12-09" (robots.txt change, no maintenance banner).

## [P15b · M7] pgvector and model plumbing: 2026-12-09 (PRs #20, #22)

### Added
- **`Scraper.Infrastructure.Ai`** (P15b part 2, ADR 0020): `AddModels()` builds the worker's `IChatClient` (Claude via
  the Anthropic SDK, or Ollama) and `IEmbeddingGenerator` (Ollama), both wrapped in the ledger decorators.
  - **Startup checks:** a bad `Ai__*` setting stops the worker with a message that names the variable.
  - **One log line** names the models (`Models: chat …; embeddings …`), never the key.
  - **Worker only:** an architecture test enforces it, so the API and autoscaler images carry no model SDK or key.
- **Ollama in Compose** (P15b part 2): an `ollama` service (CPU, host port 11435, a volume for the models), and a
  one-shot `ollama-pull` that fetches `nomic-embed-text` (and `llama3.2` when it's the chat model) on the first start.
  The worker waits for Ollama to be healthy, not for the pull.
- **Tests** (P15b part 2):
  - settings validation and `AddModels`;
  - the rule that only the Worker references the AI project;
  - opt-in smoke tests `SCRAPER_TEST_OLLAMA=1` (one real embedding, 768 floats) and `SCRAPER_TEST_ANTHROPIC=1` (one
    Haiku call, under $0.0001).
- **Docs** (P15b part 2):
  - the README architecture shows Ollama, the Claude API and the AI project, and Quick start has a Colima memory note;
  - manual-testing step 17 now covers the models;
  - `CLAUDE.md` has the new settings and the worker-only rule.
- **Cost ledger** (P15b, ADR 0020): the `model_calls` table, plus `LedgerChatClient` / `LedgerEmbeddingGenerator` in
  Application. They wrap the `Microsoft.Extensions.AI` ports and record every call, succeeded or failed: kind, model,
  tokens, cost, duration, cache hit.
  - **`ModelPrices`:** Haiku and Sonnet 5.5 at the 2026-12-07 prices, Ollama models free. An unknown model gives a null
    cost, never $0.
  - **Its own write:** `PostgresModelCallLedger` writes each row in its own transaction with
    `ON CONFLICT (id) DO NOTHING`, so a paid call survives a job rollback.
  - **Streaming is refused:** answers are request-reply, so no call can bypass the ledger.
- **Tests** (P15b):
  - prices and the two decorators (fake models);
  - an architecture rule: Application references only the AI abstractions, and Domain none;
  - Postgres: the ledger's idempotent write and the `vector` extension.
- **Docs** (P15b): manual-testing step 17; the README architecture shows pgvector and `model_calls`; the plan file
  `docs/plans/2026-12-07-p15b-pgvector-model-plumbing.md`.

### Database
- **Migration `AddModelCallsAndPgvector`** (P15b): enables the `vector` extension (ADR 0021; the vector column comes
  with the chunks) and creates `model_calls`.
- **The image is now `pgvector/pgvector:pg17`,** in Compose and CI, instead of `postgres:17-alpine`. An existing dev
  volume isn't reused: run `docker compose down -v` once.

### Configuration
- **Package:** `Microsoft.Extensions.AI.Abstractions` 10.11.1, in Application (ADR 0020's ports).
- **New settings** (P15b part 2), in `.env.example` and Compose:
  - worker: `AI_CHAT_PROVIDER`, `AI_CHAT_MODEL`, `AI_EMBEDDING_MODEL` and `AI_EMBEDDING_DIMENSIONS` → `Ai__*`, and
    `ANTHROPIC_API_KEY` → `Ai__Anthropic__ApiKey` (`:?missing`, worker only);
  - API: `MODEL_REPLY_TIMEOUT_SECONDS` → `ModelJobs__ReplyTimeoutSeconds`, checked at startup and used from P17.
  - **Existing `.env` files need these lines** (copy them from `.env.example`). Without them, compose stops on
    `ANTHROPIC_API_KEY`.
- **Packages** (the AI project only): `Anthropic` 12.58.0, `OllamaSharp` 5.5.2.

### Changed
- **P15b closed out:** its entries moved under `[P15b · M7]`. The plan index, the plan file, `CLAUDE.md` and
  `docs/STATUS.md` now mark it done. Part 2 reached `main` through PR #22, because PR #21 had merged into part 1's
  branch.

## [P15a · M7] Phase 2 decisions: 2026-12-07 (PR #19)

### Added
- **ADR 0019 "Phase 2 scope: plain RAG only"** (P15a): Parts A and B only, no Part C track (no GraphRAG, no structured
  extraction).
  - **Why:** time.
  - **The cost, stated plainly:** a ceiling of 70, about 82 % of the 85 that Track 2 could have earned in full.
  - **Also in it:** the plans P15a–P21, milestones M7–M9, and where each security and responsible-AI item is built.
- **ADR 0020 "Models, and model calls as queued jobs"** (P15a):
  - **Models:** `nomic-embed-text` on Ollama for embeddings, Claude Haiku 5.5 for answers, `llama3.2` as the free
    development fallback. Prices checked 2026-12-07.
  - **Ports and providers:** `Microsoft.Extensions.AI` ports in Application; providers in `Scraper.Infrastructure.Ai`,
    referenced by the Worker only.
  - **Every model call is a worker job,** query time included (RabbitMQ request-reply with a timeout).
  - **Cost:** a `model_calls` ledger, and an embedding cache keyed by content hash.
  - **Relation to ADR 0013:** refines it. Parsing stays in the fetch transaction; model calls never run there.
- **ADR 0021 "Vector store: pgvector in the existing PostgreSQL"** (P15a): Qdrant rejected, so there is one store, and
  citations and hybrid search are one SQL query.
- **Plan file** `docs/plans/2026-12-07-p15a-phase-2-decisions.md`.
- **`CLAUDE.md`:**
  - a "Phase 2 rules" section (9 rules, ADRs 0019–0021);
  - milestones M7 RAG core, M8 Evaluation and M9 Phase 2 delivery, with their plans.

### Changed
- **`docs/compliance/sites.md`: re-checked before Phase 2 (2026-12-07), all unchanged.**
  - **What was re-read:** the three robots.txt files, Artifact Hub's banner, jenkins.io's licence, the LF Terms of Use,
    and the forum's `/tos`.
  - **The gate:**
    - it now says "RAG", not "RAG / GraphRAG";
    - **point 4** (no training) is checked against Anthropic's Commercial Terms (§B) and the licences of the Ollama
      models;
    - **point 5** adds handles in metadata only and masked emails for chunks.
- **ADR 0014:** a dated note.
  - **Forum posts:** treated as unlicensed since 2026-12-03, which supersedes the table's "CC BY 3.0".
  - **Author handles:** Phase 2 keeps them out of chunk text.
- **Plan naming:**
  - a plan split into parts takes a letter (`p15a`), in `CLAUDE.md` and `docs/plans/README.md`;
  - the plans index has rows P15a–P21.
- **README:**
  - status: Phase 2 is in progress;
  - a new scope line: "RAG only, no Part C track";
  - the ADR range is now 0001–0021.
- **`docs/STATUS.md`:** Phase 2 is in progress with its decisions, plus what is left to build.
- **P15a closed out:** its entries moved under `[P15a · M7]`. The plan index, the plan file, `CLAUDE.md` and
  `docs/STATUS.md` now mark it done (PR #19).

## [Phase 1] Docs follow-up: 2026-12-04

### Added
- `docs/STATUS.md`: what is done per area (with plans and ADRs), what is not done yet (Phase 2, the video), and where
  the history is. It replaces the README's status paragraph.

### Changed
- **Manual testing step 9: robots.txt count corrected.** It said "at most 1" robots.txt request, but a run on
  2026-12-04 with an empty Redis cache saw 2: two of the 8 workers missed the cache within 0.18 s of each other and
  both fetched it (the cache has no lock). The step now says 1 when the cache was warm, and a few at once when it was
  empty, each still rate-limited. The rate check itself passed (4.89 req/s, limit 5).
- **README reorganised for reviewers.** It was 1,318 lines, three quarters of them manual-testing steps, and opened
  with a 15-line status paragraph. It now opens with a short intro, a one-line status and a **requirements map** (each
  requirement of the brief → how it's met → links to code and evidence), followed by Quick start (Prerequisites and
  Getting started merged). Plan numbers are gone from the README except the architecture's "current as of" line.
- **Manual testing moved to `docs/manual-testing.md`**, unchanged apart from headings one level up, links fixed for
  the new location, an intro with a step index, and the outdated "Checking P9 before P10" table removed. The README
  keeps a five-minute check and a link.
- `CLAUDE.md`: the README manual-testing rule now covers `docs/manual-testing.md` and `docs/STATUS.md`; the diagrams
  rule names both files; the layout lists them.
- Report: the captions of the database and task-state diagrams now point to `docs/manual-testing.md` (steps 2 and 8),
  and Appendix A to the README's "Quick start"; `report.pdf` rebuilt (`scripts/build-report.sh` PASS).

### Configuration
- `.gitignore`: ignore `Claude outputs/phase1-remaining-prompts.md`, local planning prompts that aren't part of the project.

## [Phase 1] Close-out: 2026-12-03

### Changed
- Phase 1 is closed: P1–P14 (milestones M1–M6) are done and merged (PRs #1–#16). `main` is tagged `phase-1` with a
  GitHub release, and the merged plan and fix branches were deleted (local and remote); their commits stay reachable
  from the PRs. README, `CLAUDE.md` and the plans index now say Phase 1 is complete and Phase 2 (RAG) comes next. The
  video is still recorded after Phase 2.

## [P14 · M6] Autoscaling on queue length: 2026-12-03 (PR #14, fix PR #15)

### Fixed
- **Autoscaler: the scale-in window restarts when the worker count changes outside the autoscaler** (P14 review,
  finding 1). `AutoscaleState` remembers the count the window was opened at (`WindowWorkers`); after a crash or a manual
  stop the old readings no longer count. Before, the window could end in a "change" to the current count, which scaled
  nothing but restarted the cooldown and the delay, or (with min 1) a scale-out from the scale-in branch. A scale-in
  target at or above the current count is now always a hold. 3 new unit tests.
- **Autoscaler: a change counts only once it is applied, and the status no longer expires while it runs** (P14 review,
  findings 2–4). The status is written to Redis *before* the scale command (a scale-in waits for the workers' drain, up
  to about 25 s, which could outlast the 30 s TTL) and written again when a poll fails, so the dashboard says "stopped"
  only when the process has stopped. The `Scaling worker X → Y` line is logged and the state (cooldown) advanced only
  after the command succeeded; a failed command logs a warning and is retried next poll. Recording the decision and
  writing the status are best-effort: a Redis error is a warning and neither loses the cooldown nor blocks scaling.
  `AutoscalerServiceTests`: 5 new tests (status before the scale, status again after a failed poll, no log line on a
  failed scale, cooldown kept after a Redis error, scaling while Redis is down).
- **`demo-autoscale.sh` on Python before 3.11** (P14 review, finding 6): the API's timestamps have 7 fractional digits,
  which `datetime.fromisoformat` only accepts from 3.11, so the demo aborted on macOS's `/usr/bin/python3` (3.9). The
  script trims them to 6 digits before parsing.
- **E2E autoscaler test** (finding 7): checks `min N, max N` instead of the default `min 2, max 4`, so it passes with
  other limits in `.env`.
- Small review findings 5 and 8: the autoscaler's project directory `/project` is a constant instead of an undocumented
  `Autoscaler__ProjectDirectory` setting (it is fixed by the compose file's mount); the `?? throw` indentation in
  `DependencyInjection.cs` is restored.

### Added
- P14 plan (`docs/plans/2026-12-03-p14-autoscaling.md`): an autoscaler container that keeps the worker count between
  min and max from the work queue length (cooldown, scale-in delay), shown on the dashboard.
- **Autoscaling policy** (P14 step 2), `Scraper.Application/Scaling/`: `AutoscalePolicy.Decide` is a pure function from
  the ready-message count, the running workers and the time to a target: wanted = clamp(ceil(ready / messages per
  worker), min, max); scale out on one reading; scale in only after a lower count has been wanted for the whole
  scale-in delay, to the highest count wanted in that window (hysteresis); no change within the cooldown; outside
  min..max it goes back inside at once. `AutoscalerOptions` validates min ≥ 1, max ≥ min, messages per worker ≥ 1.
  Ports for the next steps: `IAutoscalerLog`, `IAutoscalerStatusReader`, `IWorkQueueStats`. 22 unit tests.
- **Autoscaler service** (P14 step 3), new project `src/Scraper.Autoscaler` (Worker Service) and compose service
  `autoscaler`: every 5 s it reads the work queue's ready messages (`RabbitMqQueueStats`, now behind `IWorkQueueStats`)
  and the running workers (`docker compose ps`), applies `AutoscalePolicy` and, on a change, runs
  `docker compose --project-directory /project -p <project> up -d --no-build --no-deps --no-recreate --scale worker=N worker`
  (`ComposeScaler`, no shell, project name read from its own container label). Each change is one log line
  (`Scaling worker 2 → 4: queue 137 ready, 20 per worker`) and an entry in Redis (`RedisAutoscalerLog`:
  `autoscaler:status` with a 30 s TTL, `autoscaler:decisions` trimmed to 20). `AddAutoscalerInfrastructure` registers
  only Redis, RabbitMQ and the queue stats, so the autoscaler needs no Postgres settings. Its image is
  `dotnet/runtime:10.0` plus the docker CLI and compose plugin from `docker:29.5.2-cli`. Tests:
  `tests/Scraper.Autoscaler.Tests` (exact compose arguments, a decision is applied, logged and recorded only on a
  change, a failed scale is retried), `RedisAutoscalerLogTests` (round-trip, expiry, trim to 20) and an architecture
  rule (the autoscaler uses neither the browser nor EF Core).
- **`GET /autoscaler`** (viewer, P14 step 4): `AutoscalerStatusResponse` with `state` (running, or stopped once the
  status key has expired), min, max, messages per worker, current and target workers, queue length, `updatedAt` and the
  last 10 decisions. Read through `IAutoscalerStatusReader` (Redis), so the API never talks to Docker. Added to the auth
  matrix, the coverage guard and the OpenAPI snapshot; 3 endpoint tests with a fake reader.
- **Dashboard "Autoscaling" panel** (P14 step 4): `Workers 2 → 4 (min 2, max 4; …)` and the last 5 decisions, or
  "Autoscaler stopped; worker count is fixed". `loadDashboard` fetches `/autoscaler` and hides the panel if it can't be
  read. Vitest for the panel's running, holding, stopped and no-decision states and the dashboard loader; an E2E test
  checks the panel against the compose stack.
- **`scripts/demo-autoscale.sh`** (P14 step 5), prints PASS/FAIL. Part 1: a 585-page crawl of
  `testsite-bench:8080/delay/300/tree/…` scales the workers 2 → 4, the queue drains, and after the scale-in delay they
  go back to 2; the job completes with 585 tasks succeeded, 585 fetch rows, no duplicate URLs and `max(attempt_count) = 1`,
  and the decisions show in the log and in `GET /autoscaler`. Part 2: the autoscaler is recreated with
  `AUTOSCALER_MAX_WORKERS=2` while 4 workers crawl; the 2 stopped workers each finish and ack their in-flight task, and
  the job again completes with every task run once. Demo settings: cooldown 10 s, scale-in delay 20 s. Output saved in
  `docs/report/evidence/demo-autoscale.txt` (PASS in 172 s).
- **ADR 0018** (P14 step 6): autoscale the workers from the queue length by running `docker compose up --scale` over the
  Docker socket; records the socket's root-equivalent cost and its limits, the policy (scale out at once, scale-in delay,
  cooldown), the defaults and the rejected alternatives (Docker Engine API, socket proxy, management API, value band,
  Postgres table, min 1).

### Changed
- `docs/report/evidence/demo-autoscale.txt` re-captured after the fixes (PASS, 196 s, with Python 3.9.6). The scale-in
  went 4 → 3 → 2 this time (a reading during the drain wanted 3), so report §6.4 (PDF rebuilt), README step 16 and the
  video script allow for either path. ADR 0018 gets a note on the fixes; the P14 plan's `## Changes` records them.
- P14 closed out: its entries moved under `[P14 · M6] Autoscaling on queue length (PR #14)`; plan index says PR #14.
- `scripts/lib.sh` (P14): `workers N` stops the autoscaler before pinning a count, and `restore_workers` starts it again
  (new helpers `restore_autoscaler` and `worker_count`), so the demos and the benchmark keep their fixed worker counts.
  `demo-worker-kill.sh` re-run: PASS, with the autoscaler back afterwards.

- README (P14): intro and Manual testing name P14; the architecture diagram adds the autoscaler, the Docker socket and
  its arrows (current as of P14), the code diagram adds `Scraper.Autoscaler`; Getting started, Services, Everyday
  commands (pinning a count needs `docker compose stop autoscaler`), step 8 and step 9 (stop and restart the
  autoscaler around pinned counts), a new **step 16** (by hand and `demo-autoscale.sh`, with a policy flowchart),
  Reproducing and Troubleshooting rows. All 10 Mermaid diagrams render (mermaid-cli 12.0.1).
- CLAUDE.md (P14): the Autoscaler dependency rule, layout (`Scaling/` in Application and Infrastructure,
  `src/Scraper.Autoscaler`, `GET /autoscaler`, `demo-autoscale.sh`), the `Autoscaler__*` settings, ADRs 0001–0018, the
  P14 box ticked, and the pin-a-count command.

- Report (P14 step 7): new §6.4 "Autoscaling (bonus)" (the policy, the Compose command, the evidence from
  `demo-autoscale.txt`, the socket's cost, why live sites don't get faster); the summary, §2.1 (autoscaler bullet,
  architecture caption "current as of P14"), §2.2, the technology table (ADR 0018 row), the planning list (M6), the
  limitations (the socket instead of "not done") and Appendix A (bonus row "Done", ADRs 0001–0018) follow. The
  architecture and code-layer diagrams are copied from the README. `scripts/build-report.sh`: PASS, `report.pdf` rebuilt.
- Video script (P14 step 7): the 30 s reserve becomes the autoscaling segment (9:00–9:30, `demo-autoscale.sh` beside
  the dashboard panel); target 10:00; the start and scaling segments mention the autoscaler.

- P14 plan closed (step 8): status done, `## Changes` filled in (above-max rule, extra ports, demo log capture, README
  step 16, verification), plan index updated.

### Configuration
- `autoscaler` service in `docker-compose.yml` (P14): mounts `/var/run/docker.sock` and the repository read-only at
  `/project`, publishes no port, `restart: "no"`. New optional settings in `.env.example` and compose (with defaults):
  `AUTOSCALER_MIN_WORKERS` (2), `AUTOSCALER_MAX_WORKERS` (4), `AUTOSCALER_MESSAGES_PER_WORKER` (20),
  `AUTOSCALER_COOLDOWN_SECONDS` (30), `AUTOSCALER_SCALE_IN_DELAY_SECONDS` (60), read as `Autoscaler__*`.

## [P13 · M5] Report & video script: 2026-12-03 (PR #13)

### Added
- P13 plan (`docs/plans/2026-12-03-p13-report-video.md`): the report PDF (the brief's 7 sections, built from Markdown
  and Mermaid with Pandoc and mermaid-cli in Docker) and the narrated video (at most 10 min), with a drift check, the
  compliance re-check and a brief coverage checklist.
- **`scripts/build-report.sh`** (P13 step 4): renders `docs/report/diagrams/*.mmd` to `docs/report/img/*.png` (scale 3)
  with `minlag/mermaid-cli:12.0.1`, builds `docs/report/report.md` into `report.pdf` with Pandoc + LaTeX (Eisvogel
  template, `pandoc/extra:3.14.0-ubuntu`), checks that no image link is missing and prints PASS/FAIL. Both tools run
  from pinned Docker images; nothing is installed locally.
- **Report diagrams** (P13 step 5) in `docs/report/diagrams/` (Mermaid) and `docs/report/img/` (PNG, scale 3): copies of
  the README's architecture, code layers, data model and task states, plus three new ones taken from the code and ADRs:
  a URL's life (`url-lifecycle`: checks, queue, TryStart, robots.txt, token, fetch, outcomes, retry tiers, DLQ,
  redelivery), the worker crash and recovery (`worker-crash-sequence`, ADR 0012 with the "died after the commit" variant)
  and the content pipeline with versioning (`versioning`, ADR 0013 and `PostgresCrawlStore.WriteDocumentAsync`).
  `docs/report/mermaid-config.json` widens text wrapping so the flowcharts fit a PDF page.
- **Fault-tolerance evidence** (P13 step 6) in `docs/report/evidence/`: the output of `demo-worker-kill.sh`,
  `demo-timeout.sh`, `demo-429.sh`, `demo-dlq.sh`, `demo-versioning.sh` and `demo-browser.sh`, run on 2026-12-03 on the
  compose stack with no crawl in progress, each with its date and commit; all six `RESULT: PASS`. The report quotes
  these files.
- **The report** (P13 step 7), `docs/report/report.md` (21 pages as PDF): summary, the theme and the three sites,
  architecture and a URL's life, worker crash and recovery, the data model and versioning, technology choices (one row
  per ADR with a rejected alternative), fault tolerance (the four scenarios quoted from `evidence/`) and the benchmark,
  compliance per site with how the sites were chosen and the Phase 2 gate, how the project was planned, and
  limitations. Every number names its source file. The video link and Appendix A follow in step 9.
- `build-report.sh`: mounts `docs/` (the report shows `docs/benchmark/scaling.png`) and uses Pandoc's default code
  highlighting (LaTeX listings broke on `←` in inline code); the report sets DejaVu fonts, which cover the arrows and
  symbols used.
- **Video script** (P13 step 8), `docs/report/video-script.md`: 7 segments in 9:30 (one-command start from a fresh clone,
  the 3 crawls and scaling to 4 workers, the 4 failure scenarios, the incremental re-crawl with versions, the UI, the
  benchmark), narration points, what never goes on screen (`.env`, and forum post text, which has no stated licence),
  the recording order and the fallbacks.
- **Report Appendix A, the brief coverage checklist** (P13 step 9, ahead of the recording): one row per graded area
  and deliverable with the report section, the planned video time and the evidence file or test; the bonus
  (autoscaling, P14) is marked not done. Video link and checked times follow after the recording.
- **README and CLAUDE.md for P13** (step 10, ahead of the recording): status sentence, Manual testing "current: P13"
  and a new **step 15, "Build the report"** (`scripts/build-report.sh` → `RESULT: PASS`), `docs/report/` in the
  Documentation table and the layout, the build command, and `export-sample.sh`'s new site arguments.

### Changed
- **The report is rewritten in plainer language** (same content, diagrams and numbers; shorter sentences, less
  jargon), and **`docs/report/report.pdf` is committed** (23 pages). The video is recorded after Phase 2 (the user's
  decision): §0 and Appendix A say so, and `docs/report/video-script.md` is kept for it. P13 is marked done (PR #13);
  README status updated.
- **Forum topics in the sample export are metadata and links only** (P13 step 2, the user's decision on 2026-12-03).
  community.jenkins.io states no content licence and never links the Linux Foundation Terms of Use (its "Terms of
  Service" is the Jenkins Code of Conduct), so the LF terms' CC BY 3.0 can't be relied on. `export-sample.sql` now
  exports forum topics like unlicensed Artifact Hub packages (`contentIncluded: false`, no blocks, no list of post
  authors; title, category, tags, the topic author's handle, dates, versions, metrics and links kept), with a new
  notice. `data/sample/jenkins-community.json` was re-exported (552 documents, 554 versions, 0 blocks; 7.0 → 4.1 MB);
  the crawl and the database are unchanged. `export-sample.sh` takes optional site names and checks the forum for at
  least 100 documents with no post text.
- **`docs/compliance/sites.md`:** the forum licence TODO is closed with the evidence read on 2026-12-03 (footer,
  `/about`, `/guidelines`, `/tos`, `jenkins.io/chat/`, LF Terms of Use) and the decision; the Phase 2 gate no longer
  names CC BY 3.0 for forum posts. Same-day re-check: the three robots.txt files are unchanged and Artifact Hub
  announces no maintenance. `data/sample/README.md`, README step 14.2 and CLAUDE.md say the same.

### Fixed
- **Blazor wording** in CLAUDE.md, README ("How the code is organised") and ADR 0017: they said the brief prefers Blazor,
  but the brief leaves the UI framework open. Blazor was our own P1 choice (ADR 0006); ADR 0017 gets a dated note.
- **README "How a crawl works"**: the diagram said "ack the task, then publish the child tasks". The code commits, marks
  the child URLs seen, publishes the children with confirms and only then acks (`ProcessCrawlTask.CompleteAsync`,
  `CrawlTaskConsumerService`), as ADR 0012 says. The diagram now shows that order.

## [P12 · M5] Benchmark & sample data: 2026-12-03 (PR #11, fix PR #12)

### Fixed
- **The browser fetcher's first navigation no longer loses its deadline to the browser start-up.** The per-navigation
  deadline (`Crawler__AttemptTimeoutSeconds`) started before the browser context was fetched, so the first fetch in a
  worker counted the start of the Playwright driver, Chromium and the context against it. On a busy CI runner that left
  210 ms of a 5 s test deadline, and `PlaywrightFetcherTests.Every_navigation_takes_exactly_one_rate_limit_token` failed
  intermittently on `main`. The deadline now starts once the page is open (start-up stays bounded by Playwright's launch
  timeout). Regression test `A_cold_browser_start_does_not_count_against_the_navigation_deadline` (fails without the
  fix: about 1,100 of 1,105 ms counted).

### Added
- **Forum topics with real new versions in the sample data** (P12 step 6): an incremental forum re-crawl 17 h after the
  live crawl (2026-12-03, 600/600 pages) found 2 topics with new replies. They are now version 2 in
  `data/sample/jenkins-community.json`, with a second metrics snapshot each, beside the TestSite page with 3 versions.
  550 of the 600 pages answered `304 Not Modified`, so unchanged topics add no version and no snapshot (documented in
  `data/sample/README.md` and README step 14.3). P12 done.
- P12 plan (`docs/plans/2026-12-02-p12-benchmark-export.md`): the 1/2/4-worker scaling benchmark on `testsite-bench`
  (timed from the database's fetch timestamps, 5 interleaved runs each, a chart), one politeness run on `testsite`, and
  the sample-data export (100+ cleaned documents per site as JSON, with licence notices and licence URLs).

- **Scaling benchmark runner and chart** (P12 step 3): `scripts/benchmark-scaling.sh [runs=5]` runs interleaved rounds
  of 1, 2 and 4 workers on `testsite-bench`, then one politeness run (4 workers, `testsite`, fresh log) and
  `tools/check-rate.sh`, sampling `docker stats` (tagged with the run in progress) throughout; it writes
  `docs/benchmark/{environment.txt,results.csv,stats.csv,check-rate.txt}`. `scripts/benchmark-chart.py` (run with
  `uv run`; matplotlib 3.11.2 pinned in its inline metadata) writes `summary.csv` (mean, sample SD, min–max, speedup,
  efficiency, time per page per worker, CPU per service) and `scaling.png`.
- **Scaling benchmark results** (P12 step 4) in `docs/benchmark/`: 5 interleaved runs each of 1, 2 and 4 workers on
  `testsite-bench` (37.34 / 17.83 / 8.73 s mean = 940 / 1969 / 4023 pages/min, speedup 4.28 at 4 workers, SD ≤ 0.11 s),
  one politeness run on `testsite` (291 pages/min against the 300 pages/min limit; rate proof PASS), the raw CSVs,
  `docker stats` samples, the environment, the chart `scaling.png`, and `README.md` with the method, threats to
  validity and where the speedup flattens (the rate limit first; the Docker VM's 4 CPUs next; Postgres flat at 7–8 %;
  Playwright's cost argued from P9's measurements).
- **Sample-data export** (P12 step 5): `scripts/export-sample.sh` writes `data/sample/<site>.json` for jenkins-io,
  artifacthub, jenkins-community and testsite-versions with one read-only SQL query (`scripts/export-sample.sql`; the
  API has no links). Per document: current state, every version with its ordered blocks (API field names), links,
  every metrics snapshot and an attribution with the licence and its URL (CC deeds; SPDX pages per package). Artifact
  Hub packages without a stated licence fall back to their source repository's licence from the checked list
  (`licenseSource: "repository"`); packages with neither are metadata and link only. It checks the files (valid JSON, ≥ 100 full
  documents per live site, required fields, ≥ 1 multi-version document) and prints PASS/FAIL;
  `scripts/export-sample.sh licences` counts Artifact Hub packages with and without a licence.
- **Sample data** (P12 step 6) in `data/sample/`: 182 jenkins.io, 136 Artifact Hub (127 with their text) and 552 forum
  documents, plus the TestSite document with 3 versions, as JSON (blocks incl. 277 + 68 + 2 tables, links, versions,
  metrics, site fields), with licence notices and `README.md` (counts, format, multi-version documents, licences,
  known issues). From a fresh live crawl on 2026-12-02.
- **`docs/compliance/artifacthub-repository-licences.csv`** (P12 step 6): the hand-checked licences of Artifact Hub
  packages' source repositories (repository, package, licence, LICENSE URL, date, evidence), because only 8 of 136
  packages name a licence in their own metadata.
- **README for P12** (step 7): status, a "Reproducing the results" section (benchmark, live crawl, licence count,
  versioning demo, forum re-crawl, export; uv and the pinned matplotlib), Manual testing current = P12 with step 14
  (14.1 benchmark, 14.2 export, 14.3 forum version changes), step 8's benchmark rows from the new numbers, and
  `docs/benchmark/` and `data/sample/` in the Documentation table (ADR range 0001–0017). CLAUDE.md: layout and
  commands for the benchmark and export. No diagram changes: P12 adds no component, container, queue, table or flow.

### Changed
- P12 plan: step 6 gets its status and a step-by-step runbook for the forum re-crawl, re-export and close-out
  (from 2026-12-03 04:20 UTC), so it can be followed without the planning session.
- P12 plan: the step 6 runbook says why: a paragraph on why the forum is re-crawled (real version changes on live
  content, counters only as metrics snapshots) and a one-line reason under each step.
- **`scripts/benchmark-tree.sh` times runs from the database** (P12 step 2), not with `date +%s` (whole seconds, ±10 %
  on a 10 s run): time = the job's last `fetched_at` − `crawl_jobs.started_at`, reported as pages/min, with
  `finished_at − started_at` as a cross-check and the time per page per worker (span × workers / 585). A 9-page warm-up
  crawl (not measured) runs first after the workers start. `BENCH_OUT=<csv>` appends one row per run (`BENCH_RUN`
  numbers it). The PASS checks are unchanged.
- P11 closed out: its items moved from `Unreleased` into `[P11 · M4] … (PR #9)` below, including fix PR #10; the plan
  index marks it done.

## [P11 · M4] Web UI in Next.js: 2026-12-02 (PR #9, fix PR #10)

### Added
- P11 plan (`docs/plans/2026-12-01-p11-web-ui.md`): a Next.js web UI (login, dashboard, search, document pages) that
  replaces the Blazor template, with a BFF session cookie, types generated from the API's OpenAPI document, polling, and
  three small API endpoints the views need.

- **Three API endpoints the web UI needs** (viewer, P11 step 2): `GET /sites` (the configured sites with fetch mode,
  rate, depth and budget), `GET /documents/{id}/versions/{number}` (one version with its ordered blocks, for comparing
  versions) and `GET /documents/{id}/metrics?limit=` (metrics snapshots newest first, limit 1–200, default 50).
- **`src/Scraper.Api/openapi.json`** (P11 step 2): the committed OpenAPI document, the source of the web UI's generated
  types. `OpenApiSnapshotTests` fails when it differs from what the API serves; regenerate with
  `SCRAPER_UPDATE_OPENAPI=1 dotnet test --filter OpenApiSnapshot`.

- **Next.js web app scaffold** in `src/Scraper.Web` (P11 step 3): Next 16.4.6 (App Router, `output: 'standalone'`,
  `typedRoutes`), React 19.3, TypeScript 6.0.3 in strict mode (plus `noUncheckedIndexedAccess`,
  `exactOptionalPropertyTypes`), Tailwind CSS 4, shadcn/ui config (`components.json`, `cn()`), ESLint 9 with
  `eslint-config-next` (warnings fail), Vitest. Pinned: `packageManager: pnpm@12.25.1`, `engines.node >=26 <27`, `.nvmrc`.
  A placeholder page until the console shell (step 6).
- **Web Dockerfile** (P11 step 3): three stages on `node:26-alpine3.24` (pnpm installed explicitly: Node 26 has no
  Corepack), standalone server as the non-root `node` user on port 8080; `sharp`/libvips kept out of the output (no
  `next/image` optimization). 68 MB compressed (the base image is 65 MB of it).
- **Typed API client for the web UI** (P11 step 4): `pnpm gen:api` generates `src/lib/api/schema.d.ts` from the
  committed `openapi.json` with `openapi-typescript` 7.13; `src/lib/server/api.ts` (server-only) wraps `openapi-fetch`
  0.17 with the user's bearer token and turns a 401 into `SessionExpiredError` and other errors into `ApiError` (with
  the ProblemDetails title, detail and field errors). `src/lib/server/env.ts` validates `API_BASE_URL` and
  `SESSION_SECRET` (32+ characters); `instrumentation.ts` checks them at startup and exits with the reason. Unit tests
  for the client and the settings.
- **Web UI sign-in and route protection** (P11 step 5):
  - `/login` with a Server Action that calls `POST /auth/token` server-side and seals the token (iron-session 9) into
    the `scraper_session` cookie (httpOnly, Secure, SameSite=Lax, lifetime = token + 5 min so expiry is detected);
    field validation, "Invalid username or password.", an unreachable-API message, `next` limited to paths on this site;
  - logout as a POST Server Action;
  - `proxy.ts` (Next 16's middleware): no session → `/login?next=…`, expired → `/login?expired=1` with the cookie
    deleted, a viewer on `/crawls` or `/dlq` → the 403 view; the admin layout checks the role again;
  - `/session-expired` (deletes the cookie after an API 401 during a render) and `/forbidden`;
  - placeholder console, crawls and DLQ pages until steps 6–7;
  - unit tests for sealing, expiry, cookie attributes, every route decision, `safeNext`, the role navigation and the
    login form.
- **ADR 0017 "Next.js for the web UI"** (P11 step 12), superseding ADR 0006 (Blazor); dated notes on ADRs 0001 (one
  *backend* language), 0007 (Web is not a .NET project; contracts reach it through OpenAPI) and 0008 (the BFF holds the
  JWT). README (status, architecture diagram with the web UI and the OpenAPI contract, running and testing the UI,
  screenshots, Manual testing 13.5) and CLAUDE.md updated; P11 done.
- **Web Interface Guidelines review fixes** (P11 step 12): native selects and date inputs get explicit colours and the
  Input focus ring; a `theme-color` per theme; headings balance their lines; absolute times via `Intl.DateTimeFormat`;
  code, URLs and concepts marked `translate="no"`; `touch-action: manipulation` on controls; the search placeholder ends
  with an ellipsis.
- **Fixed:** an error page's **Try again** now refreshes the server data as well (`router.refresh()` with `reset()`); before,
  a page whose API call had failed failed again after the API was back.
- **End-to-end tests for the web UI** (P11 step 11): `@playwright/test` 1.65.1 in `src/Scraper.Web/e2e` (`pnpm e2e`,
  against the compose stack; data from TestSite only, built by `global-setup.ts`): sign-in, roles and 403s, the session
  cookie's flags, no token in the HTML or loaded scripts, expired and API-refused sessions, sign-out, starting a crawl
  followed by polling without a reload, search with highlight, site filter and paging, `<script>` in crawled text never
  running, a document's table and highlighted code, version compare, the Removed badge, not-found views, the theme;
  `SCREENSHOTS=1 pnpm e2e screenshots` writes every view in light and dark at 1440 and 390 px to `docs/screenshots`
  (and fails on horizontal overflow). CI: a new `e2e` job (`needs: web`) runs them on the whole stack; CI now runs on
  pushes to `main` and on pull requests (not twice per PR commit). TestSite's `/editable` serves a `text/html` body as
  HTML.
- **Fixed:** the document page overflowed at 390 px (grid columns sized to the widest code line); its grids now use
  `minmax(0,1fr)` columns, so code and tables scroll in their own box.
- **Web UI states and hardening** (P11 step 10): table- and document-shaped loading skeletons per segment, error
  boundaries (what failed, Try again, the server log's digest; never the message or stack), a global error page, not-found
  pages inside and outside the console; **security headers from `proxy.ts`** on every response: a CSP with a per-request
  nonce and `'strict-dynamic'` (no inline scripts), `frame-ancestors 'none'`, `object-src 'none'`, `form-action 'self'`,
  `Referrer-Policy: no-referrer`, `X-Content-Type-Options: nosniff`, a `Permissions-Policy`; every page renders per
  request so it carries the nonce (next-themes gets it too); `pnpm check:bundle` (`scripts/check-client-bundle.mjs`)
  fails the build when setting names, the token's field, the session library or the session secret's value reach a
  browser chunk; CI runs it after the build.
- **Document pages in the web UI** (P11 step 9):
  - `/documents` (site, status active/removed/both, change-date range by day, paging; a **Removed** badge);
  - `/documents/[id]`: the current version's blocks (headings one level below the title, paragraphs, lists, tables
    with caption and `th scope`, code with language label and Copy), source URL, site fields, concepts, metrics
    snapshots (`/metrics`), versions with a Compare form, the content hash;
  - **server-side highlighting** with Shiki 4.6 (`shiki/core`, the JavaScript regex engine, grammars Groovy/Jenkinsfile,
    YAML, JSON, shell, XML, Dockerfile, light and dark colours as CSS variables, rendered as React elements via
    `hast-util-to-jsx-runtime`); code blocks without a language get a conservative guess from their content, labelled
    "(detected)" (on 449 real unlabelled blocks: 183 highlighted, 266 left plain);
  - `/documents/[id]/compare?from=&to=`: a block diff (`diff` 9: blocks aligned by type and content, a removed and an
    added block of the same type paired as "changed" with a word diff), side by side from 1024 px, stacked below,
    unchanged runs folded;
  - `/pages/[id]`: the raw fetch (status, mode, validators, headers, the HTML as escaped text);
  - tests for the diff, language names and detection, the highlighter (including escaping), the block rendering, the
    removed badge and the site fields.
- **Search in the web UI** (P11 step 8): `/search` is a plain GET form (words, site from `/sites`, page), so it works
  without JavaScript and every result page has its own URL; each hit shows the title (to the document), site, kind, URL,
  the highlighted snippet and when it changed; guidance for an empty query, a message for no matches, a pager. Snippets
  pass through an allowlist sanitizer server-side (`sanitize-html` 2.18.2: `<mark>` only, no attributes, other tags
  escaped); ESLint's `react/no-danger` allows raw HTML in that one component only. Tests for the sanitizer and a hit.
- **Live dashboard, crawls and dead letters in the web UI** (P11 step 7):
  - the dashboard renders on the server, then TanStack Query 5.108.4 polls `GET /bff/dashboard` every 5 s while the tab
    is visible (none while hidden, at once on return): a health line from `/health` (read even when it answers 503),
    the latest crawl as a proportional strip plus six status cells in a fixed order (a Jenkins-style stage view), its
    recent errors, and recent crawls;
  - admins: **Start a crawl** (site from `GET /sites`, nothing pre-selected; Full or Incremental) and a dead-letter
    preview with a confirmed **Retry**;
  - admin pages: `/crawls` (site and status filters, paging, **Stop** on running crawls), `/crawls/[id]` (live while it
    runs, polling `/bff/crawls/[id]`, with its errors) and `/dlq` (paged, confirmed Retry);
  - Server Actions `startCrawl`, `cancelCrawl`, `retryDeadLetter` (role checked again on the server; an API 401 →
    `/session-expired`); GET-only polling routes that answer 401 without a session;
  - relative times computed against the data's own timestamp (no hydration mismatch); unit and component tests for the
    formatting, the status helpers, the stage strip, the dashboard's data assembly and the start-crawl form.
- **Console shell, themes and design system** (P11 step 6): design tokens grounded in Jenkins (butler-navy sidebar,
  success in Jenkins's blue rather than green, bow-tie red for failures; light and dark sets, AA contrast), Archivo
  (semi-condensed for navigation and dense cells) with JetBrains Mono for URLs and code, self-hosted through
  `next/font`; a sidebar (Admin group only for admins), a top bar with the user, a role badge, a Light/Dark/System theme
  menu (`next-themes`, follows the system by default) and Sign out; a sheet below 768 px with 44 px touch targets; a
  skip link; the restyled login page; the 403 view inside the console; page headers; shadcn/ui components vendored in
  `src/components/ui` (button, input, label, select, table, badge, tabs, dropdown-menu, dialog, skeleton, sonner,
  tooltip, separator, sheet) using the project's own `cn()`; placeholder Search and Documents pages until steps 8–9;
  a `NavLinks` component test.
- API: `POST /auth/token` and `GET /health` now declare their response bodies in the OpenAPI document (they had none,
  so the generated web types said "no body"); a test fails if a 200 response ever lacks a schema (P11 step 5).
- CI: the `web` job regenerates the API types and fails if they differ from the committed file (P11 step 4).
- CI job `web` (P11 step 3): Node and pnpm from the pinned versions, `pnpm install --frozen-lockfile`, lint, typecheck,
  unit tests, build.

### Fixed
- **Reading Artifact Hub document versions failed** (`GET /documents?site=artifacthub` and the documents page returned
  500): jsonb sorts keys by length and then bytewise, so `site_fields` came back as `{"kind": …, "site": "artifacthub",
  …}`, and System.Text.Json requires the `site` discriminator to be first by default. `SiteFieldsJsonConverter` now sets
  `AllowOutOfOrderMetadataProperties`. Stored data was already correct (no migration). Regression tests: the converter
  reads a jsonb-ordered Artifact Hub row (`ModelTests`), and every `*Fields` record survives a real jsonb round trip
  (`SiteFieldsJsonbTests`, Postgres).

### Removed
- **The Blazor project** (`src/Scraper.Web` as a .NET project, P11 step 3): it was still the unmodified template
  (Counter, Weather) and is replaced by the Next.js app; removed from `DistributedScraper.slnx`.

### Configuration
- `SESSION_SECRET` (new, in `.env.example` and compose for `web`): seals the web UI's session cookie.
- The `web` service builds from `src/Scraper.Web` and gets `API_BASE_URL: http://api:8080` (replaces `Api__BaseUrl`).

### Changed
- **API JSON numbers are strict** (P11 step 4): `JsonNumberHandling.Strict` instead of the web default that also reads
  `"2"` as 2. The OpenAPI document typed every number as "integer or string", so the generated web types were
  `number | string`; now they're `number`. A JSON request body with a number written as a string is now a 400.
- Web: TypeScript 5.9.3 instead of 6.0.3 (P11 step 4): `openapi-typescript` 7.13 accepts only TypeScript 5.
- The OpenAPI document no longer lists `servers` (P11 step 2): it named whichever host served it (`localhost:8080`, the
  test host), which made the document depend on the caller. Scalar uses the current origin.
- P10 closed out: its items moved from `Unreleased` into `[P10 · M4] … (PR #8)` below; the plan index marks it done.

## [P10 · M4] Authenticated API and full-text search: 2026-12-01 (PR #8)

### Added
- **ADR 0016 "Full-text search in PostgreSQL"** (P10 step 8): the stored weighted vector, how it stays up to date
  (computed once per write-once version, in the store's transaction), code tokenization, ranking, snippet safety, and the
  rejected alternatives (trigger, weight D for code, `simple` for code, an external engine). Dated notes in ADR 0008 (how
  auth was implemented; admin = start, stop and the DLQ; crawls are shared) and ADR 0012 (retry moved to
  `/dlq/{id}/retry`).
- **`scraper.http`** (P10 step 8): the API walkthrough for the video, 20 requests from health to a 401, for the VS Code
  REST Client (passwords from `.env` via `{{$dotenv}}`, ids chained from earlier responses). README Manual testing 12.7.
- P10 plan (`docs/plans/2026-12-01-p10-api-auth-search.md`): JWT auth with `admin`/`viewer` roles, the brief's
  endpoints at their exact paths (plus `GET /crawls` and `POST /crawls/{id}/cancel`), and weighted PostgreSQL
  full-text search.

- **`POST /auth/token`** (P10 step 2): exchanges a seeded user's username and password for a JWT (HS256 with
  `Jwt__SigningKey`, issuer and audience `scraper-api`, claims `sub`/`name`/`role`, 60 minutes). A wrong password and an
  unknown user get the same 401 ProblemDetails, and an unknown user is still checked against a dummy hash so timing
  reveals nothing. The API refuses to start without a signing key of at least 32 bytes.
- **Users seeded by the migrator** (P10 step 2): `--migrate-only` now also writes `admin` and `viewer` with PBKDF2 hashes
  (ASP.NET Core `PasswordHasher`: HMAC-SHA512, 100,000 iterations, random salt) of `Seed__AdminPassword` and
  `Seed__ViewerPassword`, as an upsert on the username, so a changed password applies on the next `docker compose up`.
- `tests/Scraper.Api.Tests` (new): the API host in memory (`WebApplicationFactory`); token issuing, expiry, wrong key,
  short key, the login endpoint and the seeder (the last two need `SCRAPER_TEST_POSTGRES`).
- README Manual testing step 12 (users and tokens), the `users` table in the ER diagram, and the setup notes.
- **Roles on every endpoint** (P10 step 3): JWT bearer authentication with the API's own validation settings; policies
  `viewer` (viewer or admin) and `admin`; a **fallback policy** that requires a signed-in user, so only `/health`,
  `/auth/token` and the API docs (`/openapi`, `/scalar`) are anonymous. `POST /crawls` needs the admin role.
- **ProblemDetails for every error** (P10 step 3), including the empty 401/403 of the auth middleware
  (`AddProblemDetails`, `UseExceptionHandler`, `UseStatusCodePages`); 401s keep `WWW-Authenticate: Bearer`.
- **OpenAPI `Bearer` security scheme** (P10 step 3): a document transformer adds it, an operation transformer marks
  every protected operation with it plus its 401/403 responses, and Scalar offers it as the preferred scheme. Endpoints
  have tags and summaries.
- API tests (P10 step 3): the **auth × role matrix** for every endpoint (no token, a token signed with another key, an
  expired token, a viewer on admin endpoints, admins and public access), a **coverage guard** that fails when an
  endpoint has no matrix row, the OpenAPI document (exact operation set, the scheme, security per operation), the old
  retry path's 404, and "Contracts references no other project".
- **Crawl list, progress and cancel** (P10 step 4):
  - `GET /crawls` (viewer): paged (`page`, `pageSize` 1–100), filters `site` and `status` (by name), newest first, with
    the six per-status task counts per crawl (one grouped query per page);
  - `GET /crawls/{id}` (viewer): the crawl, its counts (zeros included), `errorCount` and the 50 most recent failing or
    dead-lettered tasks with their last error;
  - `POST /crawls/{id}/cancel` (admin): new use case `CancelCrawl` and `ICrawlStore.CancelJobAsync` (one guarded
    update). The workers' existing "job stopped" check skips the remaining tasks without a request; 409 when the crawl
    already finished;
  - `POST /crawls` now answers with `Location: /crawls/{id}`;
  - `POST /dlq/{id}/retry` answers 409 for a task of a cancelled crawl (`RetryDeadLetterResult.JobCancelled`), so a retry
    can't restart a stopped crawl.
- **`GET /pages/{id}/raw`** (viewer, P10 step 5): the page and its latest fetch (status, lowercase headers, ETag,
  Last-Modified, fetch mode) with the raw HTML as a JSON string (never served as `text/html`); 404 for an unknown page or
  one with no recorded fetch.
- **`GET /dlq`** (admin, P10 step 5): open dead-letter entries (not retried since they were last dead-lettered), newest
  first, paged: id, task, crawl, site, URL, last error, attempt count. `scripts/demo-dlq.sh` finds its entry through it
  and checks that a retry takes the entry off the list.
- README Manual testing 12.4 (raw pages and the DLQ).
- **Document endpoints** (viewer, P10 step 6):
  - `GET /documents`: paged, most recently changed first; filters `site`, `status` (`active` or `removed`, both when
    omitted) and `from`/`to` on the current version's capture time;
  - `GET /documents/{id}`: the current version with its ordered blocks (heading, paragraph, list, code, table with cells),
    concepts, the stored `site_fields` JSON and the latest metrics snapshot; removed documents stay readable;
  - `GET /documents/{id}/versions`: every version newest first with its hash, capture time, block count and `isCurrent`.
- A query value that doesn't parse (e.g. `from=yesterday`) is now a 400 ProblemDetails in every environment
  (`RouteHandlerOptions.ThrowOnBadRequest = false`); Development used to throw (500).
- README Manual testing 12.5 (documents and versions).
- **Full-text search** (P10 step 7, ADR 0016): `GET /search?q=&site=` (viewer, paged) with `websearch_to_tsquery`,
  `ts_rank` (length-normalized) and `ts_headline` snippets computed only for the returned page; snippets are HTML-encoded
  with the matches in `<mark>`. Only current versions of pages that aren't removed are searched. No `LIKE`.
- `PostgresCrawlStore` computes a new version's search vector in the same transaction as its blocks.
- Tests: ranking title > heading > body, code-block terms (Jenkinsfile and YAML), phrase / `-word` / `or`, stop words,
  site filter, removed pages and old versions excluded, snippet safety, paging, `EXPLAIN` uses the GIN index; the store
  fills the vector once and the backfill function gives the same vector; the GIN index is in the model.
- README Manual testing 12.6 (search), the architecture diagram current as of P10 (API endpoints and roles, users,
  search vector) and an API request sequence diagram.
- `scripts/demo-content.sh` cancels its forum sample through `POST /crawls/{id}/cancel` instead of an SQL update.
- README Manual testing 12.3 (list, follow, stop a crawl) with a crawl-status diagram.
- `scripts/lib.sh`: `api_token [admin|viewer]` and `api_curl` (curl with the admin's token); `ensure_stack` fetches the
  token. `start_crawl`, `demo-content.sh`, `demo-live-sites.sh` and `demo-dlq.sh` use them.

### Database
- Migration `AddDocumentSearch` (P10 step 7): `document_versions.search_vector tsvector` with the GIN index
  `ix_document_versions_search_vector`; SQL functions `document_heading_text`, `document_body_text(id, for_index)` (code
  punctuation becomes spaces for the index) and `document_search_vector` (title A, headings B, body and code C); every
  existing version is backfilled.
- Migration `AddUsers`: table `users` (`id`, `username` unique, `password_hash`, `role`). Written only by the migrator.

### Fixed
- **Flaky `RedisRateLimiterTests.Eight_workers_together_stay_within_the_site_rate`** (P10, found by PR #8's CI): it
  required ≥ 190 ms between grants as seen by the test, but a grant is only seen when the awaiting task resumes, so a busy
  runner made two grants look 183 ms apart. It now checks the bucket's real bound, at most 6 grants (capacity 1 + 5/s) in
  any 1-second window, which tolerates scheduling delay and still fails on a burst. The limiter itself is unchanged.

### Removed
- **`POST /dead-letters/{taskId}/retry`** (P10 step 3), replaced by the brief's **`POST /dlq/{id}/retry`** (admin), where
  `{id}` is the dead-letter entry's id; no alias (no external clients). `RetryDeadLetter` and
  `ICrawlStore.ResetDeadLetterAsync` now take the entry id.

### Configuration
- Compose: `Jwt__SigningKey`, `Seed__AdminPassword` and `Seed__ViewerPassword` moved out of the shared `x-dotnet-env`
  anchor into `x-auth-env`, used only by `api` and `migrator`; workers no longer receive them (P10 step 3).
- `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 (tests only). `.env.example`: the auth comment now says what the key and the
  seed passwords are for. No new settings.

### Changed
- P9 closed out: its items moved from `Unreleased` into `[P9 · M3] … (PR #7)` below; CLAUDE.md ticks P9 and the plan
  index marks it done.

## [P9 · M3] JS rendering and pagination: 2026-12-01 (PR #7)

### Added
- P9 plan (`docs/plans/2026-11-29-p9-js-rendering-pagination.md`): Playwright fetcher for Artifact Hub, its extractor,
  and pagination-aware depth for the forum's 500+ pages.
- **ADR 0015 "Browser fetching and pagination-aware depth"** (P9 step 7): routing on `FetchMode`, one Chromium and
  context per worker, one token per navigation, the render-ready selector, redirects, failure mapping, the bot-challenge
  rule, `PaginationPathPatterns`/`ChildDepth`, rejected alternatives, and the measured results (including the shared
  queue's head-of-line blocking). Dated notes in ADR 0005 (implemented, see 0015) and ADR 0011 (one token per navigation).
- **`scripts/demo-browser.sh`** (P9 step 6, local, about 40 s): a `testsite-browser` crawl finds exactly the 5 pages that
  only exist after rendering, all fetched as `Browser`, 0 image requests, at most 1 robots.txt request, at most 5
  navigations per second; a challenge page is dead-lettered with "Bot challenge" and requested once.
- **`scripts/demo-live-sites.sh`** (P9 step 6, live, about 50 min): 4 workers crawl the three sites from their seeds and
  check P9's done criteria: ≥ 100 valid documents per site, ≥ 500 forum pages, browser-only fetches and table blocks
  for Artifact Hub, a stars snapshot per package, no challenge, no `/u/` pages; prints rejection reasons, top concepts
  and worker memory/CPU. Run on 2026-11-30: Artifact Hub 136 documents, forum 600 pages / 551 documents (49 listings at
  depth 0), jenkins.io 219 documents; workers 280 MiB median, 460 MiB max.
- README Manual testing step 11 (JS rendering and 500+ pages) with a "checking P9 before P10" order, expected output,
  and the SQL to look at rendered packages, stars, README tables and the forum's crawl shape; troubleshooting rows for
  missing Chromium, bot challenges and Artifact Hub maintenance.
- **`ArtifactHubExtractor`** (P9 step 5), on the rendered DOM: Tekton tasks, Tekton pipelines and Argo templates.
  Name, version, publisher and repository from the page title, the kind from the URL, the licence from the details (often
  absent), blocks from the description and the README only (parameter tables become table blocks), stars as a metric
  outside the hash. In-page README links that the app renders as buttons keep their words. Search pages give no document;
  the app's not-found view is a rejection. Rendered fixtures captured with the worker's own fetcher; 17 tests, including
  the static check against the rendered page and stars-changed / README-changed hashing.
- **Playwright fetcher for browser sites** (P9 step 3, `Scraper.Infrastructure.Browser`, worker only):
  - `IBrowserFetcher` port; `PoliteFetcher` routes on the site's `FetchMode` (robots.txt stays on plain HTTP).
  - `PlaywrightBrowser`: one headless Chromium and one context per worker, started on the first browser fetch,
    restarted if it disconnects; images, fonts and media aborted; `--disable-dev-shm-usage`; service workers blocked.
  - `PlaywrightFetcher`: one shared rate-limit token per navigation; `DOMContentLoaded` then the site's
    `RenderReadySelector`, within one deadline (`Crawler__AttemptTimeoutSeconds`), never network idle; redirects (server
    or client-side) reported with the final URL and no body; error statuses returned as statuses; timeouts →
    `TimeoutException`, browser/network errors → `HttpRequestException` (both transient); the 10 MB limit applies to the
    rendered page; no conditional requests.
  - **Bot challenges** (title, `cf-mitigated` header, challenge form or captcha frame) throw `BotChallengeException`,
    classified **permanent**; the worker sends no further navigation to that host. Never bypassed.
  - `SiteConfig.RenderReadySelector` (required for `Browser` sites). Artifact Hub's: README, search cards (related-package
    links excluded) or the not-found view, from the step-1 check.
  - TestSite `/js` pages (links inserted by script, a blocked image, a challenge page, a never-rendering page, server and
    client-side redirects) and a `testsite-browser` compose alias / site row.
  - Tests: new `Scraper.Infrastructure.Browser.Tests` (9 headless-browser tests behind `SCRAPER_TEST_BROWSER=1`, 7
    challenge-detection unit tests), `PoliteFetcher` routing and robots-before-navigation tests, classifier cases, seed
    checks, a guard that the worker image tag equals the `Microsoft.Playwright` version, the selector guard.
- **Pagination-aware depth** (P9 step 2): `SiteConfig.PaginationPathPatterns` (robots syntax) names a site's listing
  pages, and `SiteConfig.ChildDepth` decides each link's depth: listing page → listing page keeps the depth, every other
  link is one level deeper (a listing linked from a topic too, so topics can't restart the pagination). `ProcessCrawlTask`
  uses it per link. The forum's `/latest` and `/c/` listings stay at depth 0 and their topics are depth 1, so a crawl can
  page through hundreds of listings; the page budget bounds it. Tests: `PaginationDepthTests` and two `ProcessCrawlTask`
  cases.

### Database
- Migration `FixArtifactHubReadySelector`: Artifact Hub's render-ready selector (star count; README links and `#`
  anchors excluded from the card match).
- Migration `UpdateArtifactHubDiscovery`: Artifact Hub's seeds, prefixes, budget and render-ready selector.
- Migration `AddBrowserFetching`: `sites.render_ready_selector varchar(500) NULL`; Artifact Hub's selector; the
  `testsite-browser` site (Browser, 5 req/s, `/js`, depth 2, 50 pages).
- Migration `AddPaginationPatterns`: `sites.pagination_path_patterns text[] NOT NULL DEFAULT '{}'`; the forum's patterns
  `{/latest,/c/}` and budget 600; jenkins.io's budget 300.

### Configuration
- Compose: `testsite-browser` network alias for the TestSite container. Packages:
  `Microsoft.Extensions.DependencyInjection.Abstractions` and `Microsoft.Extensions.Configuration.Abstractions` 10.0.15
  for the browser project's registration. No new settings: the browser reuses `Crawler__UserAgent` and
  `Crawler__AttemptTimeoutSeconds`.

### Changed
- **README Manual testing rewritten for clarity:** a "how a crawl works" overview and a glossary up front, and every
  step now says what it shows, what you should see and why it works that way. Steps 3–5 now use one test page
  (`http://testsite:8080/manual-test`) instead of assuming an empty database; step 5 used to mark **every** page removed
  (`update pages set removed_at = now()` without a filter). All SQL was checked against the dev database.
- Docs for P9: CLAUDE.md (site table, compliance line, layout with the browser project, TestSite `/js` pages and the
  `testsite-browser` alias, scripts, test variables, ADRs 0001–0015), `docs/compliance/sites.md` (forum crawl shape and
  600 pages, jenkins.io budget 300), README (status, target sites, documentation table), plan index (P9 in progress).
- **Artifact Hub's render-ready selector** (P9 step 6, found by the live run): a package page is ready when its **star
  count** shows (the last API call, also present without a README). Search cards ignore links inside the README and
  in-page `#` anchors, which had matched first on some packages (3 lacked stars, 1 package without a README timed out
  five times). A package without a README is rejected with "no README (the publisher provides none)"; new fixture
  `task-no-readme.html`.
- **Artifact Hub discovery** (P9 step 5): seeds are search pages 1–7 of Tekton tasks, Tekton pipelines and Argo
  templates (140 packages; search pagination is buttons, so pages are seeded), scope narrowed to those three kinds plus
  `/packages/search`, budget 160 (147 navigations at 0.2 req/s ≈ 12.5 min). Its render-ready selector now waits for a
  package's README **and star count**, and search cards ignore README anchors.
- **`POST /crawls` accepts browser sites** (P9 step 4): the 400 "needs the Playwright fetcher" answer and the
  `StartCrawlResult.Unsupported` result are gone; `artifacthub` and `testsite-browser` start jobs like HTTP sites.
- `UnknownSiteException` and `ResponseTooLargeException` moved from Infrastructure to `Scraper.Application.Crawling`
  (with the new `BotChallengeException`), so the browser fetcher can throw them without referencing Infrastructure.
- CI installs the Chromium build of the pinned Playwright version (`playwright.ps1 install --with-deps chromium`) and sets
  `SCRAPER_TEST_BROWSER=1`.
- Site budgets for P9's targets: **jenkins-community 500 → 600 pages** (500+ pages with 100 of margin for redirects and
  duplicate listing URLs; 20 min at 0.5 req/s) and **jenkins-io 150 → 300 pages** (100+ documents; 5 min at 1 req/s).
- `scripts/demo-content.sh`: since a forum crawl now pages on to its budget, the quick demo cancels the forum job once 40
  topics are stored (the full crawl is P9's live demo), prints forum pages per depth, and checks for image **URLs** rather
  than any `.gif`/`.png` text (the Badge plugin's docs name icons such as `'completed.gif'`).
- `docs/compliance/sites.md`, Artifact Hub: the **LF Terms of Use apply** (the footer states "© The Linux Foundation";
  the terms cover the LF's websites), so the `TODO: verify` is resolved; measured requests per navigation (13–14 search,
  22–33 package); P9's narrower prefixes and explicit search-page seeds (search pagination is buttons, not links); no
  challenge on any page type; a rule to never crawl during an announced maintenance window.
- P8 closed out: its items moved from `Unreleased` into `[P8 · M3] … (PR #6)` below; CLAUDE.md ticks P8 and the plan
  index marks it done.

## [P8 · M3] Theme switch to Jenkins & CI/CD automation: 2026-11-29 (PR #6)

### Added
- ADR 0014 "Theme switch to Jenkins & CI/CD automation": the compliance failures behind it (Newswire's Gen-AI clause,
  Forge's robots.txt), the three sites, what P7 keeps, concepts as the join key, the purge migration, and the rejected
  alternatives (a scraping sandbox as Site B, `docker compose down -v`, concepts in the hash, an AI tagger, per-block
  author columns, extractor-side exclusions, the Discourse JSON API).
- P8 plan `docs/plans/2026-11-29-p8-theme-switch.md` (theme switch to Jenkins & CI/CD automation).
- robots.txt fixtures `jenkins-community.txt` (community.jenkins.io) and `artifacthub-html.txt` (artifacthub.io answers
  `/robots.txt` with its HTML index page), captured 2026-11-29.
- Jenkins theme types: `JenkinsDocFields` (section, page kind, plugins, blog authors), `ForumTopicFields` (category,
  tags, author handle, created date, accepted answer post), `ArtifactHubPackageFields` (kind, repository, version,
  publisher, licence), and `DocumentKind` values `Documentation`, `BlogPost`, `ForumTopic`, `Package`.
- **Concepts** for Phase 2's cross-site links: `ConceptTagger` (rule-based: a fixed CI/CD tool dictionary matched as whole
  words, plus `plugin:<id>` from plugins.jenkins.io links), stored in `document_versions.concepts` (GIN index) and **not
  hashed**, so extending the dictionary creates no fake versions.
- `SiteConfig.ExcludedPathPatterns` (robots syntax, checked in `IsInScope` before any request), e.g. the forum's `/u/`
  user pages and per-topic `.md`/`.rss` alternates.
- `MetricsSnapshot.Replies` (forum) and `.Stars` (Artifact Hub); `ContentMetrics` carries them.
- `DocumentValidator` rules: jenkins.io blog posts need a publish date; forum topics need category, author handle,
  creation date and post blocks; Artifact Hub packages need kind, repository and version.
- `JenkinsIoExtractor`: documentation under `/doc/` (root `div.col-lg-9`) and blog posts `/blog/YYYY/MM/DD/slug/` (root
  `div.blog-content`, authors and date from the byline); title from the `h1` (the steps reference falls back to its `h2`),
  section, page kind (`Documentation`, `StepsReference`, `BlogPost`), plugin ids from plugins.jenkins.io links. Asciidoctor
  admonitions become a label plus content and code-callout tables become ordered lists, so only real data tables
  (`table.tableblock`, option lists) become table blocks; Jenkinsfile examples become `groovy` code blocks; page navigation
  and the in-page table of contents are dropped. Registered in `AddCrawler()`.
- jenkins.io fixtures (`Fixtures/jenkins-io/`: two book pages, a steps-reference page, a blog post and the blog index,
  captured 2026-11-29) and `JenkinsIoExtractorTests` with the static check (titles, authors, dates, plugin links, every
  table cell and code block are in the raw response).
- `JenkinsCommunityExtractor`: forum topics (`/t/<slug>/<id>`) from the plain HTML Discourse serves to crawler user
  agents (never the `.json` API): title, category (most specific breadcrumb), tags (the QAPage keywords meta), author
  handle and creation date (first post), accepted answer (`itemprop=acceptedAnswer`); each post becomes a heading
  "#N · handle · date" (plus "· accepted answer") and its body. Likes (sum of the posts' upvotes) and replies
  (`answerCount`) are metrics; the topic page has no view count. The related-topics list never reaches a block.
  Registered in `AddCrawler()`.
- Forum fixtures (`Fixtures/jenkins-community/`: the `/latest` listing, a topic with replies, a topic with an accepted
  answer, and two synthetic copies: likes changed, a reply added) and `JenkinsCommunityExtractorTests`: changed likes keep
  the hash, a new reply changes it; static check.
- Tests: `ConceptTaggerTests`, excluded-path scope tests, validator tests for the three new sites, robots tests for the
  forum fixture, Artifact Hub's HTML response (no rules) and a 404 (allow all), and a store test for concepts and the new
  counters.

### Changed
- `docs/compliance/sites.md` rewritten for the **Jenkins & CI/CD automation** theme: jenkins.io (no robots.txt, content
  CC BY-SA 4.0 per its source repository, LF Terms of Use, 1 req/s), Artifact Hub (HTML instead of robots.txt, LF terms,
  publishers own package READMEs, 14–32 browser requests per page so 0.2 req/s; crawled in P9) and community.jenkins.io
  (Discourse robots.txt, posts CC BY 3.0 under the LF terms, 0.5 req/s, `/u/` and `.md`/`.rss` alternates excluded,
  crawler HTML only, never the JSON API). New sections: the **Phase 2 compliance gate** (crawl allowed, no AI clause,
  cite source and licence, no training, minimal personal data, non-commercial) and the **Theme history** (every GTA site
  checked and why it was ruled out, replaced or dropped).
- P7 closed out: its items moved from `Unreleased` into `[P7 · M3] … (PR #5)` below; CLAUDE.md ticks P7 and the plan
  index marks it done.
- ADR 0001: Node.js (TypeScript), the instructor's suggestion, is now the main rejected alternative, with the reasons for
  .NET (familiarity for an individual project, one platform for workers, auth, OpenAPI and migrations; speed isn't a
  factor because the rate limit sets the pace). The Python + Scrapy note is shortened.

### Fixed
- **Worker image: Playwright's Node.js driver wasn't executable for `pwuser`** (`-rwxr--r--`, owned by root), so the
  first browser navigation in Docker failed with "Permission denied" (found by the first compose crawl of
  `testsite-browser`; the browser tests run on the host and couldn't see it). The Dockerfile now runs
  `chmod a+rx /app/.playwright/node/*/node`; the files stay owned by root.
- **`NormalizedUrl` keeps the trailing slash.** Stripping it (since P3) merged distinct URLs: jenkins.io serves
  `/doc/book/pipeline/` and redirects the slash-less form to it, so the redirect target normalized back to the URL just
  fetched and the crawl stopped after one page; relative links also resolved one level too high. `/a` and `/a/` are now
  different URLs (tests updated, one added). The jenkins.io blog-post pattern accepts the trailing slash.

### Removed
- **The GTA theme from the code:** `GtaBoomFields`, `Gta5ModsFields`, `NewswireFields`, `GtaBoomExtractor`,
  `Gta5ModsExtractor`, their tests and fixtures (`gtaboom/*`, `gta5mods/*`), the robots fixtures `gtaboom.txt`,
  `gta5mods.txt` and `rockstar.txt` (their RFC cases are now inline robots strings), `DocumentKind.Vehicle`/`NewsArticle`/
  `Mod`, the `VehicleName` join key (replaced by concepts) and `MetricsSnapshot.Downloads`. A case-insensitive grep for
  the old theme names finds nothing in `src/` (migrations excepted) or `tests/`.

### Database
- Migration `KeepTrailingSlashInSeeds`: the jenkins.io seed URLs keep their trailing slash (`/doc/`, `/blog/`).
- Migration `SwitchThemeToJenkins`: **purges the old sites' rows** (gtaboom, gta5mods, newswire) children first, because
  every foreign key is RESTRICT; seeds `jenkins-io` (1 req/s, `/doc`, `/blog`, depth 2, 150 pages), `jenkins-community`
  (0.5 req/s, `/t`, `/latest`, `/c`, excluded `/u/` and `.md`/`.rss`/print alternates, depth 1, 500 pages) and
  `artifacthub` (Browser, 0.2 req/s, `/packages`; crawled in P9); drops `document_versions.vehicle_name` and
  `metrics_snapshots.downloads`. An existing dev database migrates by itself (verified: 271 GTA pages and 230 documents
  purged, TestSite rows kept); a fresh database migrates from scratch.
- Migration `AddThemeNeutralColumns`: `document_versions.concepts text[]` (GIN index), `metrics_snapshots.replies` and
  `.stars`, `sites.excluded_path_patterns text[]`.

## [P7 · M3] Processing, extraction, validation and versioning: 2026-11-29 (PR #5)

### Added
- ADR 0013 "Content processing pipeline": processing inside the completion transaction, the cleaner's rules, per-site
  extractors, validation and rejections, versioning (numbers, newest fetch wins, reverts), full vs incremental crawls,
  each decision with its rejected alternative.
- P7 plan `docs/plans/2026-11-29-p7-processing.md` (processing: cleaning, extractors, validation, change detection and
  versioning).

- Domain: `DocumentVersion.VersionNumber` (1, 2, 3, … per document, assigned by the store); `Document.LastProcessedAt`
  with `SetCurrentVersion(version, fetchedAt)`, so the newest fetch wins and a revert points back to the earlier version;
  `DocumentRejection` (a candidate that failed validation, with its reasons; one per crawl task); `TestSiteFields` and
  `DocumentKind.Page` for TestSite's editable pages, so versioning can be demonstrated end to end.
- Tests: `DocumentVersioningTests` (version numbers, newest fetch wins, revert, rejection reasons, TestSite hashing) and model
  tests for the new unique keys and the `TestSiteFields` jsonb round trip.

- Application `Content/` ports for processing: `IHtmlCleaner` (HTML → ordered blocks), `IContentExtractor` (one per site,
  CSS selectors, pure) returning `NotADocument` / `Extracted(DocumentCandidate)` / `Failed`, and `IDocumentValidator`.
- `DocumentValidator`: required site, URL, title (≤ 300 characters), ≥ 1 block, crawl time and site fields of the
  page's own site; GTA BOOM also needs vehicle name, manufacturer, class and a table block; GTA5-Mods an author and a
  publish date. A valid candidate comes back with its canonical content and hash; an invalid one with every reason.
- `ProcessCrawlTask` processes content in memory before the commit: a 2xx HTML body of a site with an extractor →
  extract → validate → `TaskCompletion.Content` (`Document` or `Rejected`). 304, 404/410, redirects, non-HTML bodies and
  sites without an extractor carry no content. An extractor exception becomes a rejection ("extractor error: …"), so a
  parser bug never dead-letters a good fetch. The version's capture time is the fetch time.
- Tests: `DocumentValidatorTests` and `ProcessCrawlTaskContentTests`.

- `AngleSharpHtmlCleaner` (`IHtmlCleaner`): removes scripts, styles, navigation, headers, footers, forms and buttons,
  images and media, hidden and screen-reader-only text, and elements whose id/class words name cookie banners, ads,
  share widgets or comment/Q&A sections; then emits ordered blocks: headings, paragraphs, lists (nested ones flattened),
  code (`pre`), tables (header row, colspan repeated) and `dl` spec lists as `Spec`/`Value` tables captioned by the label
  or heading before them. Loose text splits into paragraphs at `<br><br>`. Works on a clone, so extractors can read
  fields from the same parsed page. 13 tests (`AngleSharpHtmlCleanerTests`), brief Task 1.5's HTML-cleaning tests.

- `GtaBoomExtractor`: vehicle pages (`/vehicles/<name>-<4 hex>`) → title and vehicle name (`h1#vehicle-detail-heading`),
  manufacturer, class, type, seats and drive train (by `dt` label), online price, tested top speed (km/h) and lap time,
  and the release badge; blocks are the content of `main` cut before the "Tools" section. Database and tool pages have no
  document; an unreadable lap time fails the extraction. Registered in `AddCrawler()`.
- Raw-response fixtures `tests/Scraper.Infrastructure.Tests/Fixtures/gtaboom/` (Adder, Akula, database page 1, captured
  2026-11-29 with curl) with `Fixtures/README.md`, and `GtaBoomExtractorTests` including the **static check**: every
  extracted value and table cell is in the raw response's markup with scripts removed (no browser involved).

- `Gta5ModsExtractor`: mod pages (`/vehicles/<slug>`) → title, author, publish and update dates from the JSON-LD
  `CreativeWork`; version (`h1 span.version`); tags (`#tag-list`, de-duplicated: the page repeats them for mobile);
  vehicle name (the title without bracketed groups, a candidate Phase 2 key); downloads and likes from `.file-stats` as
  metrics (not hashed); blocks = the description only. Listing, sort, tag and download pages have no document. Registered
  in `AddCrawler()`.
- GTA5-Mods fixtures (listing page 1, two mods, plus two synthetic copies with only the counts or one description
  sentence changed) and `Gta5ModsExtractorTests`: "a changed download count does NOT create a version", a changed
  description does, and the static check (markup values, and JSON-LD dates in the raw response).

- `PostgresCrawlStore` writes the processed content in the completion transaction (same commit as page, fetch, links and
  children, before the ack): the document (`ON CONFLICT (page_id)`), a row lock on it, the metrics snapshot (one per
  task), then, if this fetch is the newest, the version for the content hash (`version_number` = max + 1 only for new
  content; unchanged content and reverts reuse the existing version) with its blocks, and `current_version_id` /
  `last_processed_at`. Rejections go to `document_rejections` (one per task; long titles trimmed to 300). Every write is
  `INSERT … ON CONFLICT`, so a redelivered task changes nothing. Crawls now store documents.
- `PostgresContentStoreTests` (real PostgreSQL): idempotent redelivery, blocks in order with their types and table cells,
  version 2 on changed content, a changed download count adds a snapshot but no version, revert → version 1 current,
  an older fetch committing late doesn't move the current version, rejections stored once and countable, and no content
  for a removed page.

- **Incremental crawls re-check every known page** (`StartCrawl`, mode `Incremental`): the seeds at depth 0 plus the
  site's known pages (`ICrawlStore.GetKnownPageUrlsAsync`, removed pages included, in scope, up to `MaxPages`) at depth
  `MaxDepth`, so they are fetched with their validators but not expanded. A page that disappeared answers 404/410 and is
  marked removed; a later 200 restores it. A full crawl still enqueues only the seeds. Tests: `StartCrawlIncrementalTests`
  and a store test for the known-page query.

- `TestSiteExtractor`: TestSite's `/editable/{id}` pages as documents (kind `Page`) on `testsite` and the new
  `testsite-versions` alias; TestSite's `/editable/{id}` also accepts `DELETE` (then answers 410 until a `POST`).
- `testsite-versions` site (`http://testsite-versions:8080/`, `/editable` only, depth 0, 5 req/s): a third host name for
  the TestSite container, because incremental crawls re-check every known page and `testsite` already knows ~1,000
  benchmark pages. `TestSiteFields` are shared by the local test sites.
- `scripts/demo-versioning.sh` (version 1 → edit → version 2 with version 1 kept → 304 → DELETE → removed → POST →
  restored, version 3; PASS in 8 s) and `scripts/demo-content.sh` (live: GTA BOOM 190 vehicle documents, GTA5-Mods 40
  mod documents with 40 metrics snapshots, 0 rejections, no image URLs or download links in any block; PASS in 9 min).
  `start_crawl` in `lib.sh` takes a mode. README Manual testing step 10 (content, demos, queries, full vs incremental).

### Changed
- P6 closed out: its items moved from `Unreleased` into `[P6 · M2] … (PR #4)` below; CLAUDE.md ticks P6, which
  completes milestone M2, and the plan index marks it done.
- README status names P7 (processing and versioning, milestone M3); the plan index marks P7 in progress and names
  Plebmasters Forge as P8's Site B candidate; CLAUDE.md and README list ADRs 0001–0013.
- **Site A is now GTA BOOM** (`gtaboom`, `https://www.gtaboom.com/`) instead of GTACars.net: GTACars has no terms page,
  while GTA BOOM licenses its own content CC BY-NC-SA 4.0 and has one server-rendered page per vehicle (the Phase 2 join
  key). Seeded at 0.5 req/s from the vehicles database page, allowed prefixes `/vehicles` and
  `/gta-v-vehicles-database-1fbe`, depth 3 and 200 pages (database pages 1–4, 144 vehicle pages).
- `GtaCarsFields` renamed to `GtaBoomFields` (discriminator `gtaboom`), with the fields GTA BOOM shows: manufacturer,
  class, vehicle type, price, tested top speed and lap time, seats, drive train, release.
- `DocumentValidator`: the manufacturer is no longer required for GTA BOOM (most aircraft show "-"; the Akula would have
  been rejected). Vehicle name, class and a spec table stay required.
- `AngleSharpHtmlCleaner`: tooltips (`role="tooltip"`) are removed; a list whose items hold spec lists, tables, headings or
  paragraphs is walked as sections instead of becoming one list block; text keeps a space between neighbouring block
  elements; a table caption skips description sentences and accepts `summary`/`legend`/`label` labels.
- `gta5mods` max depth 2 → 1 until P8 (listing seeds → mod pages; at depth 2 the tag and sort links use up the budget).
- `docs/compliance/sites.md`: GTA BOOM row (robots.txt, terms read in full on 2026-11-29, rate and limits), its licence
  conditions (credit and source URL, no comments or Q&A, no images, CC BY-NC-SA 4.0 on exports), and a new "Replaced"
  section for GTACars. CLAUDE.md, README (target sites, SQL examples, migration name) updated.
- robots.txt fixture `gtacars.txt` replaced by `gtaboom.txt` (captured 2026-11-29); its tests check the vehicle pages
  allowed, accounts and `/api` disallowed, and `Allow: /api/cheats/` winning over `Disallow: /api`.

### Fixed
- `StartCrawl` published every start task with depth 0, whatever the task's depth; it now publishes the task's own depth
  (it mattered once incremental crawls enqueue known pages at the depth limit).

### Database
- Migration `AddContentProcessing`: `document_versions.version_number` (`NOT NULL`, no default, unique per document),
  `documents.last_processed_at`, and the `document_rejections` table (reasons `text[]`, unique `crawl_task_id`, index
  `(site_id, rejected_at)`, RESTRICT foreign keys to tasks, pages and sites).
- Migration `AddVersioningTestSite`: seeds the `testsite-versions` site.
- Migration `UpdateSiteSeedsForContentPipeline`: deletes the `gtacars` site (nothing references it), inserts `gtaboom`,
  sets `gta5mods.max_depth` to 1.

### Configuration
- `docker-compose.yml`: the `testsite` service gets a second network alias, `testsite-versions` (no new container, no
  host port, no new setting).

## [P6 · M2] Alignment: 2026-11-28 (PR #4)

### Added
- P6 plan `docs/plans/2026-11-28-p6-alignment.md` (alignment: numbering scheme, P5 close-out, benchmark site,
  compliance values).
- Plan index `docs/plans/README.md`: every plan (P1–P13) by milestone (M1–M6) with status and link, the record of P1/P2
  (no plan files), and the rule for new plans (`YYYY-MM-DD-pN-<slug>.md`, a `Milestone:` header line).
- `testsite-bench` site (`http://testsite-bench:8080/`, 200 req/s, depth 3, 1000 pages): the same TestSite container
  under a compose network alias. `testsite` is capped at 5 req/s, so a 1/2/4-worker benchmark there only measures the
  rate limit; sites are matched by authority, so the alias gets its own row, token bucket and robots.txt cache with no
  new code path, and `testsite` keeps 5 req/s for the politeness demos.
- `scripts/benchmark-tree.sh [workers] [testsite|bench]`: the `bench` profile crawls `testsite-bench` with 50 ms of
  simulated latency per page (`/delay/50/tree/…`) and prints a `BENCH …` summary line; `start_crawl` takes a site id.
  Measured: 1 worker 15.0 pages/s, 4 workers 58.5 pages/s (3.9×).
- TestSite logs the request host (`HIT <time> <host> <path> <user-agent>`), so the two site profiles can be told apart.
- Tests: `RateLimitTests`, `SiteCatalogTests` (both TestSite profiles resolve by authority and id, with their own
  limits; real Postgres), model tests that the real sites are seeded at ≤ 1 req/s and the bench site on its own host,
  and `Test_site_profiles_have_separate_buckets` (real Redis).

### Changed
- P5 closed out: its items moved from `Unreleased` into `[P5 · M2] … (PR #3)` below; CLAUDE.md ticks P5.
- Labels moved to the P/M numbering scheme (P = one plan, numbered once; M = a milestone grouping plans by area), so
  plans and milestones are no longer paired one to one: CLAUDE.md milestone list (M1–M6 with P1–P13) and plan-changes
  rule, README status line, settings table and Manual testing, CHANGELOG headings and old entries (with a Numbering
  note), ADR 0008 (auth in P9), a `Milestone: M2` line in the P3/P4/P5 plan headers (P3 status: done, PR #1), and a
  renumbering note in the P5 plan's Changes.
- `StartCrawl` tells API callers the Playwright fetcher arrives in P8 (was P6); `.env.example` and `CrawlEndpoints`
  comments name P9 for auth.
- `RateLimit.MaxRequestsPerSecond` 5 → 200 (room for `testsite-bench`); the "real sites stay polite" guard moved
  into a model test on the seeded sites (≤ 1 req/s).
- `tools/check-rate.sh` counts only requests to `testsite:8080`, so benchmark traffic in the same log can't fail the
  5 req/s proof (on a mixed log it would see 73 requests in one second).

- `docs/compliance/sites.md`: rate TODOs replaced with the decided values and reasons (GTACars 0.5 req/s,
  GTA5-Mods 0.5 req/s; Newswire 0.2 req/s, ≤ 200 pages, as seeded); local test sites listed. GTA5-Mods Terms of Use
  and Privacy Policy read in full: nothing on robots, scraping, bots or AI. Rockstar Terms of Service (2025-02-28) read
  in full: §2.3 explicitly forbids using the content as source material for Generative AI Tools (which Phase 2 RAG
  does) and §6.4(3) covers information-collecting bots.
- **Site B decision:** Rockstar Newswire will be replaced by another JS-rendered site whose terms allow crawling and AI
  use; the switch is the first step of P8 (CLAUDE.md, README and the plan index say so). Newswire stays seeded until
  then and can't be crawled meanwhile (`POST /crawls` rejects browser sites).

### Fixed
- ADR 0010 said the upsert write paths were P4; they were built in P5.
- `Test_site_profiles_have_separate_buckets` was timing-based and failed once in CI ("20 bench tokens took 631 ms",
  bound 600 ms: each wait adds up to 25 ms of jitter). It now compares testsite's bucket state in Redis before and after
  20 bench tokens (deterministic), and keeps only a loose timing bound (< 2 s; 3.8 s if bench were held to 5 req/s).

### Database
- Migration `AddTestSiteBenchProfile`: `sites.requests_per_second` widened from `numeric(4,2)` to `numeric(6,2)`
  (lossless) and the `testsite-bench` row seeded.

### Configuration
- `docker-compose.yml`: the `testsite` service gets the network alias `testsite-bench` (no new container, no host port,
  no new setting).

## [P5 · M2] Queue, workers and fault tolerance: 2026-11-27 (PR #3)

### Added
- P5 plan `docs/plans/2026-11-27-p5-queue-workers-fault-tolerance.md` (queue, workers and fault tolerance).
- Domain: `CrawlTaskStatus.Skipped`, `CrawlTask.DiscoveredByTaskId` (lineage), restart of a stale `InProgress` task after a
  crash, `Skip` / `ResetForRetry`; `CrawlJob.Reopen`; `DeadLetterEntry.RetriedAt`.
- `RetryPolicy` / `RetryOptions` / `TaskDecision`: classifies an attempt (succeed, page removed, skip, retry in a delay
  tier honouring Retry-After, or dead-letter after `MaxAttempts` / at once for permanent errors), and the
  `CrawlTaskMessage` contract for the work queue.
- Crawl ports `ICrawlStore`, `ITaskQueue`, `ILinkExtractor`, `ICrawlBudget`, `IFailureClassifier`, batch seen-set operations
  (`FilterUnseenAsync` before the insert, `MarkSeenAsync` after the commit) and `ISiteCatalog.FindByIdAsync`.
- Use cases: `ProcessCrawlTask` (claim → fetch → one-transaction completion → mark seen → publish children → ack;
  duplicates re-publish queued children), `StartCrawl`, `RetryDeadLetter`, `RecordDeadLetter`.
- `PostgresCrawlStore` (`ICrawlStore`): raw `INSERT … ON CONFLICT` upserts for pages (newest fetch wins, 404/410 set
  `removed_at`, a later success clears it), fetches (one per task), links, child tasks (the parent's outbox) and dead
  letters, plus guarded status updates. `[PostgresFact]` tests run in a throw-away migrated database when
  `SCRAPER_TEST_POSTGRES` is set; they prove that completing the same task twice leaves the same rows.
- `AngleSharpLinkExtractor` (`<a href>`, `<base href>`, skips mailto/javascript/tel, same-page and `rel=nofollow` links),
  `RedisCrawlBudget` (atomic `INCRBY` page budget per job), Redis seen-set batch operations (`SMISMEMBER` / `SADD`), and
  `FailureClassifier` (transient network/timeout/database/cache/broker errors vs permanent vs unknown).
- RabbitMQ topology (`RabbitMqTopology`): `crawl` → `crawl.tasks` (quorum, delivery limit 5, at-least-once dead-lettering
  to `crawl.dlx` → `crawl.dead`) and one retry queue per delay tier (`crawl.retry.<tier>`, TTL, dead-lettered back to the
  work queue). `RabbitMqTaskQueue` publishes persistent messages with publisher confirms and `mandatory`;
  `RabbitMqQueueStats` reads the work queue length. `[RabbitFact]` tests run when `SCRAPER_TEST_RABBITMQ` is set.
- Worker `CrawlTaskConsumerService` on a generic `RabbitMqConsumer` (prefetch 1, manual ack, graceful stop): runs
  `ProcessCrawlTask` per message in its own scope and acks only after it returns (after the commit); retries go to their
  delay tier and give-ups to the dead-letter exchange (both confirmed) before the ack; unknown failures are rejected.
  SIGTERM finishes and acks the in-flight task (host shutdown timeout 25 s). `AddCrawlQueue()` (API + worker) and
  `AddCrawler()` (worker) register it all; the per-attempt HTTP timeout reads `Crawler__AttemptTimeoutSeconds`.
- Worker `DeadLetterRecorderService`: consumes `crawl.dead` and writes `dead_letter_entries` for every dead-lettered task,
  with the reason from the worker (`x-reason`) or the broker (`x-death`: delivery limit, rejected); retries later if the
  database is down.
- API (no auth yet): `POST /crawls` `{siteId, mode?, seeds?}` → 202 `{jobId, seedCount}` (404 unknown site, 400 browser site /
  invalid seeds / mode, 503 queue unavailable) and `POST /dead-letters/{taskId}/retry` → 202 (404, 409). `/health` adds
  `queueLength` (ready tasks in `crawl.tasks`). Contracts: `StartCrawlRequest`, `StartCrawlResponse`, `HealthResponse.QueueLength`.
- TestSite failure endpoints for the demos: `/delay/{ms}/…` (any path, slowed; relative links stay slow),
  `/flaky/{key}?status=429|503&failures=N&retryAfter=S`, `/hang/{key}?hangs=N`, `/fail/{key}` (500 until
  `POST /fail/{key}/heal`), `/editable/{id}` (ETag / Last-Modified / 304, changed with POST) and the benchmark tree
  `/tree/{path}?branch=8&depth=3` (585 pages by default).
- Demo scripts (`scripts/`, shared `lib.sh`), each printing PASS/FAIL: `demo-worker-kill.sh` (SIGKILL mid-task →
  redelivered, 13/13 pages, 0 duplicates; SIGTERM → in-flight task finished and acked once), `demo-timeout.sh`,
  `demo-429.sh` (Retry-After honoured), `demo-dlq.sh` (dead-lettered after 4 attempts, then retried via the API) and
  `benchmark-tree.sh` (585 pages, 0 duplicates, about 4.8 pages/s at the site's 5 req/s limit).
- ADR 0012 "Queue topology, retries and fault tolerance" (topology and crash/recovery diagrams, per-tier delay queues vs
  per-message TTL and head-of-line blocking, ack after commit, outbox via child rows, error classification).

### Database
- Migration `AddTaskLineageAndBenchmarkSite`: `crawl_tasks.discovered_by_task_id` (self FK, RESTRICT, indexed),
  `dead_letter_entries.retried_at`, and `testsite` raised to 5 req/s and 1000 pages for the 585-page benchmark tree.

### Changed
- README reorganized: table of contents; one place each for setup (with a settings table), commands, tests and
  troubleshooting (previously repeated across "Run", "Tests and checks" and "Manual testing"); target sites as a table;
  manual-testing steps now refer to those sections instead of repeating them.
- P4 closed out: its items were folded into the P4 section below; CLAUDE.md milestones updated.
- `tools/check-rate.sh` counts only the crawler's requests and checks the token-bucket bound (at most ⌊rate × W⌋ + 1
  requests in any 1 s and 10 s window, average ≤ limit) instead of a minimum gap, which network jitter undercuts at
  5 req/s. Default limit 5 (TestSite's new rate).
- README: status names P5; settings table adds the retry tuning; Tests lists the three integration-test
  variables; Manual testing adds crawling through the queue, the fault-tolerance demo table and the 5 req/s rate proof.
- CLAUDE.md: layout lists the P5 components, ADRs 0001–0012 and `scripts/`.

### Configuration
- Optional worker settings `QUEUE_MAX_ATTEMPTS` (5), `QUEUE_RETRY_DELAYS` (`5,30,120,600` s) and
  `CRAWLER_ATTEMPT_TIMEOUT_SECONDS` (30) in `.env.example` and `docker-compose.yml` (`${VAR:-default}`); the demo scripts
  restart the workers with short values.
- CI `build-test` job adds `postgres:17-alpine` and `rabbitmq:4` service containers and sets `SCRAPER_TEST_POSTGRES` /
  `SCRAPER_TEST_RABBITMQ`, so every Postgres and RabbitMQ integration test runs on each push.
- `docker-compose.yml` publishes RabbitMQ's AMQP port on host port **5673** (integration tests from the host; avoids a
  local broker on 5672). README URLs updated.

## [P4 · M2] Crawl core and politeness: 2026-11-27 (PR #2)

### Added
- P4 plan `docs/plans/2026-11-27-p4-crawl-core-politeness.md` (crawl core and politeness).
- `RobotsTxt`: RFC 9309 robots.txt parser (group selection by product token, then `*`, then allow-all;
  longest match wins, Allow wins ties, `*` / `$` patterns, 500 KiB cap; 2xx parse, 4xx allow all,
  5xx disallow all), with tests against the captured Rockstar, GTACars and GTA5-Mods robots.txt files.
- `NormalizedUrl.Scheme` / `Host` / `Authority` / `Path` / `PathAndQuery`, and `SiteConfig.IsInScope(url)`
  (same scheme and authority as the base URL, path under an allowed prefix by whole segments).
- Application crawl ports (`IRobotsPolicy`, `ISeenUrlStore`, `IRateLimiter`, `IFetcher`, `ISiteCatalog`) and the
  `PoliteFetcher` use case: known site → in scope → robots.txt → fetch; blocked URLs never reach the network,
  redirects are reported (normalized) but not followed.
- `RedisSeenUrlStore`: one Redis set per crawl job (`crawl:{jobId}:seen`, 7-day expiry); `SADD` is the atomic
  check-and-mark shared by all workers. `[RedisFact]` tests run against a real Redis when `SCRAPER_TEST_REDIS` is set.
- `RedisRateLimiter`: per-site token bucket in an atomic Lua script (`token-bucket.lua`, capacity 1, Redis `TIME`
  as the clock) shared by all workers; tested with 8 independent connections staying within 5 req/s.
- `RedisRobotsPolicy`: robots.txt checks with a shared Redis cache per origin (24 h after 2xx/4xx, 5 min after
  5xx or network errors), fetched through `IFetcher` so it's rate-limited, following up to 5 same-site redirects.
  `CrawlerOptions` reads `Crawler__UserAgent` and derives the robots.txt product token.
- `HttpFetcher` and the `AddCrawler()` registration: the "crawler" HttpClient retries 429/503/timeouts/connection
  errors (3 retries, exponential backoff with jitter, honors Retry-After up to 60 s), takes a shared rate-limit
  token on **every attempt** (`RateLimitingHandler` sits inside the retry pipeline), has a 30 s per-attempt and
  5 min total timeout, sends `Crawler__UserAgent` and conditional headers, never follows redirects, refuses
  hosts that aren't configured sites, and caps responses at 10 MB. `SiteCatalog` caches the `sites` table for 5 min.
- TestSite: `/robots.txt` (disallows `/private/`), `/pages/{n}` (each links to the next), `/status/{code}`
  (429/503 send `Retry-After: 2`), and a `HIT <UTC time> <path> <user-agent>` log line per request.
- Worker `FetchProbeService` (off unless `Crawler__ProbeUrl` is set) fetches one URL in a loop through the full
  polite pipeline, and `tools/check-rate.sh` checks TestSite's request log: 8 workers → 0.997 req/s at a 1 req/s limit.
- ADR 0011 "Politeness pipeline" (shared Lua token bucket, rate limit on every attempt, no automatic redirects,
  RFC 9309 robots semantics, per-job seen set).

### Changed
- P3 closed out: its late items were folded into the P3 section below, and CLAUDE.md milestones
  updated for P4 (crawl core & politeness) and what follows (frontier, consumers, parsers, stores).
- P3 plan notes that the upsert stores and depth semantics move to P5.
- README: intro names P4; Manual testing adds the Redis-backed test run and the 8-worker rate-limit proof.
- CLAUDE.md: layout lists the P4 crawl components, ADRs 0001–0011 and `tools/check-rate.sh`.
- `docs/compliance/sites.md`: Rockstar Newswire headless check **passed** (HTTP 200, 21 article links, no
  challenge) and a note that its robots.txt blocks named AI crawlers, which matters for Phase 2 RAG.

### Database
- Migration `AddTestSite`: seeds a 4th site, `testsite` (`http://testsite:8080/`, Http, 1 req/s, depth 3, 100 pages),
  used for the shared rate-limit proof.

### Configuration
- New optional setting `CRAWLER_PROBE_URL` → `Crawler__ProbeUrl` (worker only; empty = probe off) in `.env.example`
  and `docker-compose.yml`.
- CI `build-test` job runs a `redis:7-alpine` service container and sets `SCRAPER_TEST_REDIS`, so the
  Redis-backed tests run on every push (locally they're skipped unless the variable is set).

## [P3 · M2] Domain model and persistence: 2026-11-27 (PR #1)

### Added
- Domain value objects: `NormalizedUrl` (canonical http(s) URLs) and `ContentHash` (SHA-256 over
  canonical content via `DocumentContent`, which excludes metrics, links, raw HTML and timestamps, per ADR 0009).
- Domain entities: `SiteConfig`, `CrawlJob`, `CrawlTask`, `DeadLetterEntry`, `Page`, `PageFetch`,
  `Link`, `Document`, `DocumentVersion`, `ContentBlock` / `TableBlock`, `MetricsSnapshot`, and the
  site-field records `GtaCarsFields`, `NewswireFields`, `Gta5ModsFields`.
- EF Core configurations for every entity, with snake_case naming (`EFCore.NamingConventions` 10.0.1).
- Tests: 53 domain unit tests (URL normalization, hashing) and 14 model tests (migration matches
  the model, unique natural keys, no cascade deletes, site fields JSON round trip).
- ADR 0010 "Content storage model" and the P3 plan in `docs/plans/`.
- `docs/CHANGELOG.md` (this file), and a CLAUDE.md rule to update it with every change.
- CLAUDE.md "Plan changes rule": every change made while implementing a plan is explained in that plan's `## Changes` section.
- README "Manual testing" section (start the stack, inspect the schema, check idempotent upserts, RESTRICT deletes and migration re-runs), and a CLAUDE.md rule to keep it current.

### Database
- Migration `AddDomainModel`: 11 tables (`sites`, `crawl_jobs`, `crawl_tasks`, `dead_letter_entries`,
  `pages`, `page_fetches`, `links`, `documents`, `document_versions`, `content_blocks`,
  `metrics_snapshots`), unique natural-key indexes for idempotent upserts, and every foreign key `ON DELETE RESTRICT`.
- Seeded sites: `gtacars` (Http, 0.5 req/s), `newswire` (Browser, 0.2 req/s), `gta5mods` (Http, 0.5 req/s).

### Changed
- CLAUDE.md: milestones (P3), layout, ADR range, a new persistence-rules section.
- `docs/compliance/sites.md`: seeded rate limits noted next to each site.
- README intro now names the current step (P3) instead of P2.

### Configuration
- No new settings. A local `.env` (git-ignored) can be created from `.env.example`.
- `docker-compose.yml` publishes PostgreSQL on host port **5434** and Redis on **6381**, so they can be
  inspected from the host without clashing with a Postgres/Redis already running there on 5432/6379.
  Container-to-container connections are unchanged (`postgres:5432`, `redis:6379`). README URLs updated.

## [P2 · M1] Skeleton: 2026-11-23

### Added
- .NET 10 solution (`.slnx`) with Domain, Application, Infrastructure, Infrastructure.Browser,
  Contracts, Api, Worker, Web and a local test site; central package management.
- `/health` endpoint (Postgres, Redis, RabbitMQ, active workers), the `--migrate-only` migrator flag
  and the worker heartbeat.
- Architecture tests enforcing the dependency rule.
- Dockerfiles and `docker-compose.yml` (Postgres 17, Redis 7, RabbitMQ 4, migrator, api, worker, web, testsite).
- GitHub Actions CI: format check, build, tests, image builds.
- README, CLAUDE.md, ADRs 0001–0009 and site compliance notes.

### Database
- Empty `InitialCreate` migration.

## [P1 · M1] Planning: 2026-11-23

### Added
- Theme (GTA V vehicles and updates), target sites, stack and solution layout decisions.
