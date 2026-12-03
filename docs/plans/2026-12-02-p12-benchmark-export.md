# P12: Scaling benchmark & sample data export

- **Date:** 2026-12-02
- **Milestone:** M5 Evaluation & delivery
- **Branch:** `p12-benchmark-export` (from `main` at `69580f5`)
- **Goal:** The benchmark results for the report (1/2/4 workers on `testsite-bench`, one politeness run on `testsite`,
  a chart) and the sample-data deliverable (100+ cleaned documents per site as JSON, with licence notices).
- **Status:** done
- **Approval:** confirmed via /save-plan (2026-12-02), including the two Decision 5 amendments (early licence count,
  licence URLs)

## Drift check (read 2026-12-02)
| # | Drift | Effect on P12 |
|---|---|---|
| 1 | P11 is merged (PR #9, 2026-12-02) plus fix PR #10, but its items are still under CHANGELOG `Unreleased`, the index row has no PR number, and the P11 plan has no close-out entry | Step 1 closes out P11 (as P11 did for P10) |
| 2 | `benchmark-tree.sh` times runs with `date +%s` (whole seconds; P6 noted ±1 s on a 10 s run = 53–65 pages/s) | Metrics move to database timestamps (step 2) |
| 3 | `fetched_at` is taken **after** the response arrives (`ProcessCrawlTask.cs:72`); `crawl_jobs.started_at` is set at `POST /crawls` (`StartCrawl.cs:45-46`) | Total time = last `fetched_at` − `started_at`; cross-check `finished_at − started_at` |
| 4 | A worker processes one task at a time: prefetch 1 (`RabbitMqConsumer.cs:35`) | Throughput ≈ N / (latency + overhead per task): the basis of the scaling and flattening explanation |
| 5 | P6 baseline: 15.0–15.4 pages/s with 1 worker, 58.5 with 4 (≈ 3.9×), 50 ms latency | Reference point; 50 ms kept (decision 2) |
| 6 | The API exposes **no links** (`DocumentResponse` has no links field) | The export reads Postgres directly (read-only), not the API |
| 7 | The stack is down and there is **no `pgdata` volume**: no crawled data locally | A fresh live crawl (`demo-live-sites.sh`, ≈ 48 min) and a forum re-crawl are needed before the export |
| 8 | **The repository is public** | The export is a publication: licence obligations are real, especially for Artifact Hub packages without a licence (decision 5) |
| 9 | `sites.md`: "TODO: verify that the LF terms cover community.jenkins.io" | The notice says CC BY 3.0 "as stated by the LF Terms" and credits every handle either way; the TODO stays open and is reported |
| 10 | `ForumTopicFields` holds only the first poster's handle; every post's handle is in its heading block (`#N · handle · date`) | Forum attribution is parsed from the post headings |
| 11 | matplotlib isn't installed; `uv` is. Machine: Apple M5, 10 cores, 32 GB | Chart script with PEP 723 inline metadata (matplotlib pinned), run with `uv run`; the Docker VM's CPU/RAM are recorded |
| 12 | `Claude outputs/` is untracked | Not touched |

## Steps (one commit each; every commit updates `docs/CHANGELOG.md`)
- [x] 1. `docs: close out P11 and add the P12 plan`
  - CHANGELOG `Unreleased` → `[P11 · M4] Web UI in Next.js: 2026-12-02 (PR #9, fix PR #10)`, plus a new empty
    `Unreleased`.
  - Plan index: P11 ✅ (PR #9), P12 🔄 with a link to this file. P11 plan: close-out entry. This plan file is added.
- [x] 2. `feat(scripts): measure benchmark runs from fetch timestamps` (`scripts/benchmark-tree.sh`)
  - An unmeasured **warm-up crawl** of `/tree/<key>w?depth=1` (9 pages) after the workers are recreated (JIT, connection pools).
  - Metrics from the database:
    - `span_s` = max(`fetched_at`) − `crawl_jobs.started_at`;
    - `pages_per_min` = 60 × 585 / `span_s`;
    - `job_s` = `finished_at − started_at` (cross-check);
    - `post_fetch_ms_p50` = median(`completed_at − fetched_at`): extraction plus the DB commit. If it grows with
      workers, the database is the bottleneck.
  - `BENCH_OUT=<csv>` appends one CSV row per run: utc, profile, workers, run, job, pages, the metrics, `passed`, tasks
    per worker.
  - The existing PASS checks are unchanged.
- [x] 3. `feat(scripts): add the scaling benchmark runner and chart`
  - `scripts/benchmark-scaling.sh [runs=5]`:
    - writes `environment.txt` (macOS, CPU, `docker info` CPUs and memory, image ids, commit);
    - **5 interleaved rounds** of 1, 2 and 4 workers on `bench`;
    - recreates `testsite` (clean log), then **one politeness run** `benchmark-tree.sh 4 testsite` and `tools/check-rate.sh`;
    - samples `docker stats` every 2 s into `stats.csv`;
    - then runs the chart script.
  - `scripts/benchmark-chart.py` (uv, matplotlib pinned) writes:
    - `summary.csv`: per configuration, the mean, sample SD, min–max, speedup and efficiency;
    - `scaling.png`: two panels against worker count: total time with min–max bars, and pages/min with an
      ideal-linear line, the politeness point and the 300 pages/min (5 req/s) line.
- [x] 4. `docs(benchmark): add scaling results, chart and analysis`
  - Run step 3, commit `docs/benchmark/{results.csv,summary.csv,stats.csv,environment.txt,scaling.png,README.md}`.
  - The README covers the method, a results table, and **where the speedup flattens and why**:
    - **rate limit:** the politeness run stays at about 290 pages/min whatever the worker count; the bench cap
      (12,000 pages/min) is far away;
    - **DB writes:** the trend in `post_fetch_ms_p50` and the Postgres CPU in `stats.csv`;
    - **the Mac's CPU:** the crawler, Postgres, RabbitMQ, Redis and TestSite share one Docker VM;
    - **Playwright's cost:** not benchmarked (the benchmark is HTTP only). Argued from P9's measurements: about
      280 MiB per worker, 13–33 requests per navigation, the 0.2 req/s site limit.
- [x] 5. `feat(scripts): add the sample data export`
  - `scripts/export-sample.sh` + `scripts/export-sample.sql` (psql, read-only, `jsonb_build_object`, ordered by URL
    so output is deterministic).
  - Writes `data/sample/<site>.json`: site, licence notice, export time, `documents[]`.
  - Per document:
    - id, url, kind, title, status, first seen / removed, concepts, current `siteFields`;
    - `attribution`, including a **licence URL** (SPDX licence URL for Artifact Hub packages, the CC BY-SA 4.0 deed
      for jenkins.io, the CC BY 3.0 deed for forum posts);
    - `links[]` (url, text);
    - `versions[]`: number, hash, capturedAt, title, publishedAt, siteFields, ordered `blocks[]` (tables and code included);
    - `metrics[]`: every snapshot.
  - Artifact Hub packages whose publisher states no licence are exported as **metadata and link only** (no README blocks).
  - Built-in **PASS/FAIL checks:**
    - valid JSON;
    - ≥ 100 full documents per live site (for Artifact Hub, only packages with a licence count);
    - the required arrays on every document;
    - a licence block in every file;
    - ≥ 1 document with ≥ 2 versions.
- [x] 6. `data: add the sample export with licence notices`
  - Check the Artifact Hub maintenance banner, then run `demo-live-sites.sh`.
  - **Right after the live crawl, before any export, count Artifact Hub packages with a licence.** If fewer than 100,
    top up by crawling more search pages at 0.2 req/s.
  - `demo-versioning.sh`: the guaranteed multi-version document (TestSite `/editable`, 3 versions, removed and
    restored), exported as `testsite-versions.json`.
  - **At least 12 h later:** an incremental forum re-crawl (600 pages, ≈ 20 min at 0.5 req/s). Topics with new
    replies get version 2, and every topic gets a second metrics snapshot.
  - Export. `data/sample/README.md` holds the counts, the schema, the multi-version documents (URL and source) and
    the licence notice:
    - jenkins.io: CC BY-SA 4.0, © Jenkins project, a source URL per document, the deed URL. ShareAlike:
      `jenkins-io.json` itself is released under CC BY-SA 4.0;
    - forum: CC BY 3.0 under the LF Terms, the deed URL, each document's post-author handles plus the topic URL;
    - Artifact Hub: each package's publisher, repository, licence (SPDX id and licence URL) and package URL; packages
      without a stated licence are listed as metadata only.
  - **Status: done (2026-12-03).** The live crawl, the licence count and fallback, the versioning demo and the first
    export (commit `fecc92b`) on 2026-12-02; the forum re-crawl and the re-export on 2026-12-03 (Changes).
    **Correction:** "every topic gets a second metrics snapshot" (above, and in the runbook's reasoning) was wrong for
    an incremental crawl. Unchanged topics answer 304 and get no snapshot; see Changes.
  - **Runbook for the rest of step 6** (from the repo folder; any time after 04:20 UTC):
    - **Why we do this:** the brief asks for at least one document with several versions. The TestSite page proves the
      versioning mechanism, but its changes are staged by us. Re-crawling the real forum after its users had time to
      reply shows change detection on live content: a topic with new posts gets a new version (its content hash
      changed), while the counters that move all the time (likes, views, replies) only add a metrics snapshot and
      never a version (ADR 0009). The 12 h gap gives the forum time to change.
    - **Don't** run `docker compose down -v`: the re-crawl compares against the stored topics. **Don't** run another
      forum crawl beforehand. `docker compose stop` overnight is fine.
    1. **Start the stack and the re-crawl:**
       ```bash
       docker compose up -d
       bash -c 'source scripts/lib.sh && ensure_stack && workers 4 && start_crawl https://community.jenkins.io/latest jenkins-community Incremental'
       ```
       The last line prints the **job id**; copy it. The crawl takes about 20 minutes: it re-checks the 600 known forum
       pages at 0.5 req/s.
       *Why:* `Incremental` re-fetches every page already stored, so each topic is compared with yesterday's version,
       at the forum's polite 0.5 req/s; 4 workers is the same setup as the live crawl.
    2. **Wait until it's done** (or watch the dashboard at http://localhost:8081):
       ```bash
       bash -c 'source scripts/lib.sh && wait_for_job <job-id> 2400 && job_status <job-id>'
       ```
       Expected: `Completed`.
       *Why:* exporting while the crawl is still running would capture only part of the changes.
    3. **See what changed:**
       ```bash
       bash -c 'source scripts/lib.sh && sql "
       select count(*) filter (where n >= 2) as topics_with_new_versions, count(*) as topics
       from (select d.id, count(v.id) n from documents d join pages p on p.id = d.page_id
             join document_versions v on v.document_id = d.id where p.site_id = '\''jenkins-community'\'' group by d.id) x"'
       ```
       - **Expected:** some topics with 2 versions, out of about 552.
       - **If none changed:** the TestSite document still meets the requirement. Note it in Changes, and repeat 1–3
         later if a real example is wanted.
       *Why:* it shows, before exporting, whether real changes were found, and gives the numbers for the docs.
    4. **Re-export and check:** `scripts/export-sample.sh` → `RESULT: PASS`. Its multi-version list should now show
       forum topics `(2 versions)` next to the TestSite page.
       *Why:* the committed files must contain the new versions and second snapshots, and the checks prove the files are
       still complete (100+ documents per site, every field, licences).
    5. **Workers back to the default:** `docker compose up -d --scale worker=2 worker`.
       *Why:* step 1 scaled to 4 workers; the stack's default (and what the other demos expect) is 2.
    6. **Docs, then commit:**
       - `data/sample/README.md`: replace "Forum topics with new replies: still to come" with the count and 2–3
         example URLs; update the forum's counts in the table. (The "about 1,104" snapshots expected here was wrong:
         unchanged topics answer 304 and add none. The real count was 554.)
       - This plan: a dated Changes entry (job id, counts, PASS); tick step 6; `Status: done`.
       - `docs/plans/README.md`: P12 ✅. `CLAUDE.md`: tick P12. `README.md`: drop "the forum re-crawl … is still to
         run" from the status line.
       - `docs/CHANGELOG.md`: a line under `Unreleased`.
       - Commit `data: add forum topics with new versions to the sample export`, then `git push`. PR #11 updates by
         itself. Tick its "Before merging" box, check CI is green, and merge.
       - Or, after step 2 shows `Completed`, ask Claude to "finish step 6": it does steps 3–6.
       *Why:* the project rules record every change in the plan, the CHANGELOG and the index, in the same commit; once
       this is in, P12 is complete and PR #11 can be merged.
- [x] 7. `docs: update README, CLAUDE.md and changelog for P12` (P12's ✅ in the index and CLAUDE.md came with step 6's close-out)
  - README: status line; a "Reproducing the results" section (the commands from steps 3 and 6; prerequisites: uv, a
    quiet Mac on mains power); Manual testing current = P12; step 8 rows from the new numbers; new step 14 (export checks).
  - CLAUDE.md: P12 ticked; layout adds `docs/benchmark/` and `data/sample/`; benchmark and export commands.
  - Diagrams: **no change** (P12 adds no component, container, queue, table or flow). Noted in Changes; the
    "current as of" line stays P11.
  - This plan's Changes entry; index ✅.

## Tests
No new .NET, unit, integration or E2E tests are planned (P12 changes no .NET code). The approved plan verifies with
script checks (PASS/FAIL, like the other demo scripts):
- **Step 2/3/4, `scripts/benchmark-tree.sh` checks (per run):** job Completed, 585 tasks, 585 succeeded, 0 duplicate
  URLs, 585 fetch rows. Run by `scripts/benchmark-scaling.sh` (15 bench runs + 1 politeness run).
- **Step 3/4, rate proof:** `tools/check-rate.sh` PASS after the politeness run; politeness pages/min ≤ 300 (+2 %).
- **Step 5/6, `scripts/export-sample.sh` checks:** valid JSON; ≥ 100 full documents per live site (licensed packages
  only for Artifact Hub); required arrays on every document; licence block in every file; ≥ 1 document with ≥ 2 versions.
- **Every step:** existing suites unaffected; CI green (`dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`, web jobs).

## Method
- Workload: the same 585-page tree (branch 8, depth 3); a new key per run → new job, new URLs, fresh seen set and budget.
- Profile `testsite-bench` (200 req/s) with `/delay/50/` on every page.
- 5 measured runs per configuration (more than the minimum of 3; ≈ 40 s each), interleaved, each after a warm-up crawl.
- Reported: mean ± SD, min–max, speedup = mean time(1) / mean time(N), efficiency = speedup / N.

## Threats to validity
- One machine: target site, broker, database and workers compete for the same CPUs in one Docker VM; not a real cluster.
- Constant 50 ms latency, no jitter or bandwidth limit; a higher real latency makes the speedup *more* linear (the fixed
  overhead is a smaller share).
- n = 5: spread is reported, not significance claims.
- The database grows across runs; the interleaved order spreads that effect.
- macOS background load and thermal throttling: other apps closed, mains power, environment recorded.
- Tree ramp-up (1 page, then 8) leaves workers idle at the start.
- The timing definition leaves out the last commit and ack (minor; `job_s` cross-checks it).
- HTTP only: Playwright's cost is argued from P9's numbers, not measured here.

## Files touched
- **New:** `scripts/benchmark-scaling.sh`, `scripts/benchmark-chart.py`, `scripts/export-sample.sh`,
  `scripts/export-sample.sql`, `docs/benchmark/{results.csv,summary.csv,stats.csv,environment.txt,scaling.png,README.md}`,
  `data/sample/{jenkins-io,artifacthub,jenkins-community,testsite-versions}.json`, `data/sample/README.md`, this plan
- **Edited:** `scripts/benchmark-tree.sh`, `README.md`, `CLAUDE.md`, `docs/CHANGELOG.md`, `docs/plans/README.md`,
  `docs/plans/2026-12-01-p11-web-ui.md` (close-out)
- **No .NET code, migrations or settings change.**

## Done criteria
- 15 bench runs PASS (585/585, 0 duplicates, 585 fetch rows each).
- The politeness run PASSes, stays ≤ 300 pages/min (+2 %), and `check-rate.sh` PASSes.
- `docs/benchmark/*` committed, including `scaling.png` and the flattening analysis.
- `export-sample.sh` PASS: ≥ 100 full documents each for jenkins.io, Artifact Hub (licensed packages) and the forum;
  ≥ 1 multi-version document named with its source; licence notices with licence URLs.
- README, CLAUDE.md, CHANGELOG and the plan index updated; CI green; status → done.

## Decisions & trade-offs
1. **Export straight from Postgres with SQL:** the API has no links, and a new .NET tool is more code for a one-off.
2. **Keep 50 ms of latency:** comparable with P6's numbers.
3. **Total time from database timestamps:** microsecond resolution, independent of the script's polling.
4. **Multi-version documents from both sources:** TestSite guarantees one; the forum re-crawl shows real changes.
5. **Artifact Hub packages without a licence: metadata and link only, no README blocks.** The repo is public, and a
   README without a licence can't be redistributed. Amended on approval:
   - only packages with a licence count toward the 100; their number is checked right after the live crawl, before
     the export, and topped up with more search pages if needed;
   - every attribution carries a licence URL (SPDX licence URL; CC deed URLs), because Apache-2.0, MIT and CC BY
     require passing on the licence text or a link to it, not just an id.
   **Amended 2026-12-02 (user, after the live crawl; see Changes): repository licence as a fallback.** Only 8 of 136
   packages state a licence, so a package without one takes its source repository's `LICENSE`, checked by hand per
   repository and recorded in `docs/compliance/artifacthub-repository-licences.csv` (`licenseSource: "repository"`).
   Packages with neither stay metadata and link only.
   Known limitation: `ArtifactHubExtractor.License()` reads only the page's "License" entry, so a package whose
   repository has a `LICENSE` file but no metadata licence is treated as unlicensed (safe, but shrinks the export;
   mentioned in the report).

## Alternatives considered
- **Export through the API:** rejected, no links in `DocumentResponse`.
- **A .NET export tool:** rejected, more code than a read-only SQL query for a one-off deliverable.
- **Wall-clock timing (`date +%s`):** rejected, whole-second resolution (±10 % on a 10 s run).
- **Export every Artifact Hub README, licensed or not:** rejected, republishes unlicensed text in a public repo and
  contradicts our own compliance notes.

## Out of scope
- Benchmarking the browser (Playwright) path; more than 4 workers.
- Changing extractors (e.g. reading licences from repositories) or any .NET code.
- Resolving the `sites.md` LF-terms TODO for the forum (reported, stays open).
- Diagram changes (no new component, container, queue, table or flow).

## Risks
- **Bot challenge or Artifact Hub maintenance during the live crawl:** stop and retry later; never bypass.
- **Fewer than 100 licensed Artifact Hub packages:** topped up with more search pages; if that isn't enough, stop and ask.
- **No forum topic changes between crawls:** the TestSite document still meets the requirement; reported.
- **Export size:** about 550 forum topics; if a file exceeds about 20 MB, record it in Changes and ask before splitting
  or capping.
- **A small speedup or noisy results:** the real numbers are reported with the bottleneck evidence.
- **No `uv` on another machine:** the README gives a pinned `pip install` fallback.

## Changes
- **2026-12-02: step 1, P11 closed out and this plan committed.**
  - As planned: CHANGELOG heading `[P11 · M4] Web UI in Next.js: 2026-12-02 (PR #9, fix PR #10)` with a new
    `Unreleased`; index P11 ✅ (PR #9), P12 🔄; the P11 plan's status names both PRs and has a close-out entry.
  - Verified: `git diff` touches only the CHANGELOG heading block, the two index rows, the P11 plan's status and its new
    entry (docs only, no build needed).
- **2026-12-02: step 2, benchmark runs timed from the database; the post-fetch metric replaced.**
  - **`post_fetch_ms_p50` dropped:** the first run printed 0.0 ms. `ProcessCrawlTask.CompleteAsync` gets the fetch time
    as its `at` (`ProcessCrawlTask.cs:84-86`), so a successful task's `completed_at` *is* its `fetched_at`, and the
    difference measures nothing. Replaced by **`cycle_ms` = span × workers / 585**: the time one worker spends per page.
    Anything above the 50 ms latency is overhead per page (queue, extraction, commit); if it grows with the worker
    count, the workers contend (database, CPU). Changing the store to record a separate completion time would be a .NET
    change, which the plan rules out.
  - The warm-up crawl uses the key `w<key>` (not `<key>w`), so the per-worker log count (`/tree/<key>`) doesn't count
    warm-up tasks.
  - Verified on the rebuilt stack: `BENCH_OUT=… scripts/benchmark-tree.sh 1 bench` → PASS, 37.5 s = 936 pages/min,
    cycle 64.1 ms; `… 4 bench` → PASS, 8.7 s = 4034 pages/min, cycle 59.5 ms, 145–147 tasks per worker. Both CSV rows
    written with a single header.
- **2026-12-02: step 3, runner and chart; two runner bugs fixed in the trial.**
  - A 1-round trial first aborted: `docker compose images --format` takes no Go template (now the plain table), and the
    EXIT trap's `kill "${sampler:-0}"` became `kill 0` before the sampler existed, signalling the whole process group
    (exit 144). Now a `stop_sampler` function kills and reaps the sampler once; it also stops the "Terminated" noise
    and the trap's exit status 1 seen on the second trial.
  - Added beyond the plan: `check-rate.txt` (the rate proof's output is kept with the results), and `stats.csv` rows
    carry the phase (`bench-w4-r2`, `polite-w4-r1`, `idle`) so CPU can be averaged per configuration in `summary.csv`.
  - matplotlib pinned to **3.11.2** (what uv resolved on 2026-12-02; uv picks a managed Python 3.12).
  - `environment.txt` shows the **Docker VM has 4 CPUs and 7.7 GiB** (of the Mac's 10 cores and 32 GB): a limit for
    the analysis.
  - Verified: second trial `scripts/benchmark-scaling.sh 1` → every run PASS, check-rate PASS, 4 CSV rows, summary
    and chart written (1/2/4 workers: 37.4 / 18.1 / 8.9 s; politeness 120.7 s = 291 pages/min). The trial's files were
    deleted; step 4 does the real run.
- **2026-12-02: step 4, benchmark run and analysed.**
  - `scripts/benchmark-scaling.sh 5` → RESULT PASS, exit 0 (the step 3 exit-status fix confirmed), 609 s. 16/16 runs
    PASS (585/585, 0 duplicates, 585 fetch rows), check-rate PASS (max 5 in any 1 s, 4.794 req/s).
  - Results: 1/2/4 workers 37.34 ± 0.11 / 17.83 ± 0.09 / 8.73 ± 0.10 s = 940 / 1969 / 4023 pages/min, speedup 2.09
    and 4.28 (efficiency 1.05 and 1.07); politeness 120.72 s = 291 pages/min.
  - **Different from what the plan expected:** the speedup doesn't flatten between 1 and 4 workers on the bench
    profile. It's slightly better than linear, and the overhead per page drops (13.8 → 10.9 → 9.7 ms). The analysis
    says so plainly. It gives the better-than-linear part as an unmeasured hypothesis (idle vCPU wake-ups with a
    single worker), and *extrapolates* where it would flatten: the bench rate limit at about 12 workers, the VM's
    4 CPUs at about 17. Measured flattening comes from the politeness run (the rate limit). Postgres stays at 7–8 %
    CPU.
  - Numbers in `docs/benchmark/README.md` checked against `results.csv` (largest `job_s − span_s` = 8 ms) and the
    database (13,068 TestSite pages after the session).
- **2026-12-02: step 5, export script; json instead of jsonb.**
  - The SQL builds `json`, not `jsonb` as planned: jsonb sorts keys by length (`documents` before `exportedAt`,
    `blocks` before `number`), which makes the files hard to read. json keeps the order written; the script
    pretty-prints with Python (`indent=2`, UTF-8 kept). Stored `site_fields` stay jsonb as they are.
  - Added: `scripts/export-sample.sh licences` (the plan's "count licensed packages right after the crawl" as a
    command), and a `documentCount` per file.
  - Forum credits: the regex `^#[0-9]+ · (.+?) · ` over the current version's heading blocks; `unknown` is skipped.
  - Verified on the TestSite data: after `scripts/demo-versioning.sh` (PASS, 3 versions) the export wrote valid JSON
    for all four sites; the multi-version check found the `/editable` document with 3 versions; the three live-site
    checks FAILed as expected (no live data yet). The trial files were deleted; step 6 exports the real data.
- **2026-12-02: step 6 (most of it), live crawl, licence fallback and export; the forum re-crawl is still to come.**
  - **Artifact Hub check:** a web fetch of artifacthub.io returned only the app shell, with no maintenance text. The
    only announced window (30 Nov) had passed.
  - **`scripts/demo-live-sites.sh`:** 36.5 min, 4 workers.
    - Artifact Hub: 136 documents, 3 rejections (no README). Forum: 600 pages (48 listings, 552 topics).
      jenkins.io: 300 pages.
    - 0 dead letters, 0 challenges, 0 `/u/` pages; Artifact Hub table blocks present.
    - **One FAIL: 3 packages without a stars snapshot** (`test-kaniko/kaniko`, `shortbrain-tekton-tasks/go-crane-image`,
      `redhat-tekton-experimental-tasks/go-ko-image`). Their stored pages have no "Star package" control, so the
      extractor stored a snapshot without stars. These aren't the rejected packages. This is P9's render-readiness
      area, not P12's: recorded as a known issue in `data/sample/README.md`, not fixed here (no .NET changes in P12).
  - **Plan stop condition hit: 8 of 136 packages with a licence** (`export-sample.sh licences`).
    - Not an extractor miss: only 15 stored fetches contain a "License" label at all.
    - 97 packages come from `tektoncd-legacy/tekton-catalog-tasks` (the Tekton catalog), whose metadata names no
      licence. More search pages couldn't fix a 6 % rate.
    - Stopped and asked. The user chose **option 1, the source repository's licence**, after asking about its risks
      (wrong repository mapping, licences per file or per version, Apache-2.0 duties, marking, a stale list).
  - **How each repository was checked** (2026-12-02, via the GitHub API, read-only):
    - **The mapping comes from evidence, not names.** Every package page links its source manifest on GitHub, and a
      query confirmed that every package of each wildcard repository links the repository assigned to it (Tekton
      catalog 97/97).
    - **Licences:**
      - Apache-2.0: `tektoncd/catalog`, `conforma/cli`, `kubevirt/kubevirt-tekton-tasks` (also at tag v0.26.0, the
        tag the manifests use), `shortbrain/tektoncd-catalog`, `robertjr14/tektoncd-catalog`.
      - GPL-3.0: `startxfr/tekton-catalog`, on the `stable` branch the manifests use.
      - None: `QuanZhang-William/my-kaniko`.
    - **Red Hat:** its catalog's `p` branch (the published catalog) has no `LICENSE`. So every one of its 21 packages
      was traced through the manifest's `tekton.dev/source` instead:
      - 13 come from `openshift-pipelines/task-containers`, `task-git`, `task-buildpacks`, `task-openshift` and
        `shortbrain/golang-tasks`, all Apache-2.0;
      - 8 come from `openshift-virtualization/openshift-virtualization-pipelines-tasks`, which shows no licence
        through the API. Those stay metadata-only. The mapping is therefore per package where needed (a `package`
        column; `*` = the whole repository).
    - No repository has a `NOTICE` file. A search of the unlicensed READMEs for licence or copyright notices found
      only a Microsoft EULA mention (about running Windows), not a notice on the README text.
  - **Export changes:**
    - The list lives in `docs/compliance/artifacthub-repository-licences.csv`. `export-sample.sh` loads it into a
      temporary table, and the SQL falls back to it.
    - Attribution adds `licenseSource`, `sourceRepository`, `licenseFile` and `licenseCheckedAt`.
    - The `licences` mode counts the three groups: 8 with their own licence, 119 via their repository, 9 with neither.
    - `sites.md` describes the rule.
  - **Verified:** `scripts/export-sample.sh` → PASS.
    - Full documents: 182 jenkins.io, 127 Artifact Hub, 552 forum, plus the 3-version TestSite document.
    - 0 documents missing a field. Files: 6.8 + 1.5 + 6.6 MB (under the 20 MB threshold).
    - Spot checks: a repository-licensed package (Apache-2.0, LICENSE URL, check date, 33 blocks, a stars snapshot);
      a forum topic crediting 6+ handles with likes and replies; 277 tables and 676 code blocks on jenkins.io.
  - **jenkins.io gave 182 documents** (P9: 219) from the same 300-page budget. More of the budget went to pages that
    produce no document (redirects); not investigated further, as it's above 100.
  - **Still open in step 6:** the incremental forum re-crawl at least 12 h after the live crawl (that is, from
    2026-12-03 04:20 UTC), then re-export. The box stays unticked until then.
- **2026-12-02: step 7, docs; P12 stays in progress.**
  - As planned: README status, "Reproducing the results", Manual testing current = P12, new step 14, step 8's
    benchmark rows (now pages/min from the database), Documentation table; CLAUDE.md layout and commands.
  - **Not done yet, on purpose:** P12 isn't ticked in CLAUDE.md, the index stays 🔄, and the status stays `in-progress`.
    Step 6's forum re-crawl is still open, and the README status says so.
  - Added: step 14.3 (the forum re-crawl as a copy-paste step, through `bash -c` because `scripts/lib.sh` needs bash,
    not macOS's default zsh). The Documentation table's ADR range was stale (0001–0016) and is now 0001–0017.
  - Diagrams: unchanged (no new component, container, queue, table, relationship, site or flow); the architecture's
    "current as of" line stays P11.
  - Verified: `bash -n` on every script; step 14.2's Python one-liner runs against the committed export; the diff has
    no Mermaid changes. No .NET or web code changed in P12, so build and tests are as on `main`.
- **2026-12-02: runbook for the rest of step 6.**
  - Added under step 6: its status (what's done, what's left) and a step-by-step runbook for the forum re-crawl,
    re-export and close-out, so it can be followed on 2026-12-03 without this session. No change to the approach.
- **2026-12-02: the runbook explains why.** A "Why we do this" paragraph for the forum re-crawl as a whole, and a
  one-line *Why* under each of its six steps.
- **2026-12-03: step 6 closed, forum re-crawl and re-export; P12 done.**
  - **Re-crawl:** incremental, job `01a23b32-e4cf-728a-bf19-6c6fc571019a`, 2026-12-03 09:18:40–09:38:43 UTC (20 min),
    17 h after the live crawl, 4 workers.
    - 600/600 tasks succeeded, 0 dead letters, 0 challenges, 0 `/u/` pages, 0 pages marked removed, 0 new topics (the
      600-page budget went to the known pages).
  - **Real version changes: 2 of 552 topics.** Both are genuine new replies:
    - `/t/connection-issue-between-jenkins-server-and-windows-agent/18898`: 43 → 48 blocks, replies 8 → 9;
    - `/t/introduction-laraib-tariq-interested-in-contributing-gsoc-2027/37787`: 17 → 21 blocks, replies 4 → 6, last
      post dated 2026-12-03.
    - Each got version 2 with a new content hash; version 1 is kept.
  - **Different from the plan: 550 of 600 fetches answered `304 Not Modified`.**
    - Discourse sends `ETag`/`Last-Modified` for its crawler HTML, and the incremental crawl asks conditionally
      (since P7), so only 50 pages came back with a body: 48 listings and the 2 changed topics.
    - A 304 has no body, so nothing is extracted and **no metrics snapshot is taken**. The plan's "every topic gets a
      second metrics snapshot" (step 6) and the runbook's "about 1,104" were wrong: the forum has 554 snapshots.
    - It's a finding for the report: the 304s are cheap for the forum (which is the point of incremental crawls), but
      counters of unchanged topics go stale until a full crawl.
    - Corrected in `data/sample/README.md`, README step 14.3 (with a status-code query) and the "Reproducing the
      results" table.
  - **Re-export (the user had already run it; re-run to check):** `scripts/export-sample.sh` → PASS.
    - Full documents unchanged: 182 / 127 / 552.
    - **3 documents with several versions:** the 2 forum topics and the TestSite page (3 versions).
    - Only `jenkins-community.json` changed in content (+2 versions, +2 snapshots, 7.0 MB). The other three files
      differ only in `exportedAt`.
  - Workers were still at 4 (runbook step 5 not done yet); scaled back to 2.
  - Close-out: step 6 ticked; status `done`; index P12 ✅ (PR #11); CLAUDE.md P12 ticked; README status without the
    "still to run" note.

