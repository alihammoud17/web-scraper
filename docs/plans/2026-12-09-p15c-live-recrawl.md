# P15c: Live re-crawl of the three sites

- **Date:** 2026-12-09
- **Milestone:** M7 RAG core
- **Branch:** `p15c-live-recrawl` (from `main` at `c1367dc`), one PR
- **Goal:** Fresh content from the three real sites on the Phase 2 stack (pgvector image, Ollama, worker model
  clients), so P16a chunks current data. Run, check, record. Code only if the crawl fails.
- **Status:** done (PR #23, merged 2026-12-10)
- **Approval:** approved in plan mode (2026-12-09)
- **ADRs:** none new (0019–0021 apply)

## Context
The P12 data (live crawl 2026-12-02 + forum re-crawl 2026-12-03) lives only in `data/sample/`. The local `pgdata`
volume was recreated in P15b (`docker compose down -v`) and holds only a TestSite crawl. P15b also changed the
Postgres image and added Ollama and model settings to the worker, so the re-crawl also proves the Phase 1 crawl still
works on the Phase 2 stack.

## Steps

- [x] **0. Close out P15b: check only.** Already done in `c1367dc` (plan status done, index ✅ PRs #20/#22, CHANGELOG
  `[P15b · M7]` heading, `CLAUDE.md` ticked, STATUS row). Recorded in Changes, no edits, the way P15b recorded P15a.

- [x] **1. Compliance before crawling** (one request each, with our User-Agent from `.env`):
  - Artifact Hub banner: `curl -s -A "$UA" https://artifacthub.io/ | grep -o 'artifacthub:motd[^>]*'`. **If it announces
    maintenance overlapping the run: stop and wait** (sites.md rule).
  - The three robots.txt files (jenkins.io 404, Artifact Hub app HTML, forum = fixture `jenkins-community.txt`).
  - Record one dated line "Re-checked 2026-12-xx (P15c)" at the top of `docs/compliance/sites.md`.

- [x] **2. Stack**
  - `colima start` (Docker via Colima), `docker compose build` from the branch (the scripts use `--no-build`).
  - Fresh database, keeping the Ollama model: inspect `pgdata` first (expect only the P15b TestSite crawl), then
    `docker compose down && docker volume rm web-scraper_pgdata && docker compose up -d`. Counts per site then equal
    this crawl alone, as in P12.

- [x] **3. Re-crawl:** `scripts/demo-live-sites.sh 2>&1 | tee <scratchpad>/demo-live-sites.txt` (4 workers, ≈ 35–40 min;
  P12: 36.5 min). Its checks: ≥ 100 documents per site, forum ≥ 500 pages, browser-only Artifact Hub fetches, table
  blocks, stars snapshots, 0 challenges, 0 `/u/` pages.
  - **Known non-blocker:** P12 had 3 packages with no "Star package" control → the stars check FAILed. If it recurs,
    record it; not a crawl failure, no fix here.

- [x] **4. Counts.** The script prints pages, documents, rejections and minutes per job; versions and blocks come from one
  read-only query per site (documents, `document_versions`, `content_blocks`, tables, links, `pages` fetched, grouped by
  `site_id`), plus the run time from `crawl_jobs`. Record in the plan's Changes and a compact table in `docs/STATUS.md`,
  next to P12:

  | Site | P12 (2026-12-02) | P15c |
  |---|---|---|
  | jenkins-io | 300 pages, 182 docs, 182 versions, 21,752 blocks | … |
  | artifacthub | 136 docs (3 rejected), 136 versions, 2,753 blocks | … |
  | jenkins-community | 600 pages (48 listings), 552 docs, 552 versions*, 10,284 blocks | … |
  | Run time (4 workers) | 36.5 min | … |

  \* 554 after the 12-03 incremental re-crawl; P15c is one full crawl, so compare with 552. Explain notable
  differences (new blog posts, new topics, packages added or removed) in one or two lines.

- [x] **5. Fix only what blocks the crawl** (a selector broken by a site redesign, a worker that won't start on the new
  stack, a challenge → stop, never bypass). Any fix: smallest change + a test with a new fixture, `dotnet test`,
  re-run the affected site's crawl. If a fix pushes the PR past ~1,000 lines, stop and propose a split.

- [x] **6. Docs (same commit):**
  - this plan, with `## Changes`; index row 🔄 → ✅;
  - `docs/STATUS.md`: date, "Phase 2 plumbing" area gains the re-crawl result (or a new row "Live re-crawl"), "not done"
    list drops it;
  - `docs/CHANGELOG.md` `[Unreleased]`: the re-crawl and the compliance re-check (+ any fix);
  - `CLAUDE.md`: tick P15c at close-out;
  - No README / manual-testing / diagram changes: nothing new is testable and no component changes (unless step 5
    changes code). `data/sample/` is **not** re-exported (P20's data dump).

## Tests
- **Live run (end to end, manual):** `scripts/demo-live-sites.sh` ends PASS (or only the known stars FAIL, recorded).
- **Count check (SQL, manual):** the per-site query matches the script's documents per job; every site ≥ 100
  documents; forum ≥ 500 pages.
- **Stack sanity (manual):** `docker compose logs worker | grep Models:` shows the model line on each worker, and
  `model_calls` is still empty (the crawl makes no model call).
- **Step 5 only, if a fix is needed (unit/integration):** a test with a new fixture for the fixed extractor or
  startup path; `dotnet test`, `dotnet format --verify-no-changes`.
- **Added during implementation (unit, always run):** `PlaywrightBrowserTests` in
  `tests/Scraper.Infrastructure.Browser.Tests`: images, fonts and media blocked; Artifact Hub's view counter blocked;
  pages, other API calls, the views stats read and a URL with a query string continue. Run with `dotnet test`; the
  existing browser tests (`SCRAPER_TEST_BROWSER=1`) cover the route itself.
- **Docs:** Markdown renders; index, STATUS and CHANGELOG agree.

## Decisions & trade-offs
- **Fresh database, Ollama volume kept:** per-site counts then equal this crawl alone, comparable with P12's fresh
  crawl; removing only `pgdata` avoids re-pulling `nomic-embed-text`.
- **Versions and blocks from a one-off query, not a script change:** the script already reports pages and documents;
  adding columns to it isn't needed for one record.
- **Compare with 552 forum versions, not 554:** P12's 554 includes the incremental re-crawl; P15c is a single full
  crawl.
- **Stars FAIL is not a blocker:** a known P9 render-readiness gap (3 packages in P12), recorded rather than fixed.

## Alternatives considered
- **Re-crawl on top of the existing volume:** rejected; mixes old TestSite data and makes counts per site less clear.
- **`docker compose down -v`:** rejected; it also deletes the Ollama model volume.

## Out of scope
- Re-exporting `data/sample/` (P20's data dump).
- Fixing the missing stars snapshots, any extractor change not needed for the crawl to finish.
- README, manual-testing and diagram changes (nothing new to test).

## Size
Docs only, ≈ 150–200 changed lines (mostly this plan). A step 5 fix stays within the limit or triggers a split proposal.

## Changes
- **2026-12-09: Run, one compliance fix, results.**
  - **Step 0 checked:** P15b was already closed out in `c1367dc` (plan done, index ✅ PRs #20/#22, CHANGELOG heading,
    `CLAUDE.md` ticked, STATUS row). No edits.
  - **Step 1, one change found: Artifact Hub's robots.txt.** It was the app's HTML on 2026-12-07 (P15a). Now it is a
    real file (200 `text/plain`): `User-agent: *` / `Disallow: /api/v1/packages/*/*/views$`, the package-view counter.
    jenkins.io is still 404, the forum still matches the fixture (apart from the fixture's comment line), and the
    banner is the KubeCon notice (severity "info"), so no maintenance.
    - **Why it matters:** our crawl never requests that URL itself, but each package page we render runs the site's
      script (`useTrackView`), which POSTs to it after 3 s on the page. The script skips automated browsers
      (`navigator.webdriver`), and the server filters bot User-Agents (artifacthub/hub #4976, "Harden package views
      tracking", 2026-12-07). That keeps us off it today, but only through the site's code.
    - **Decision (the user's): block it, then crawl.** `PlaywrightBrowser`'s existing route (already aborting images,
      fonts and media) now also aborts any request whose path matches the rule (`IsBlocked`, a regex of the robots
      pattern with `$` anchoring the end). This is the plan's step 5, for compliance rather than a broken crawl.
      Tests: `PlaywrightBrowserTests` (above). `docs/compliance/sites.md` has a "Re-checked 2026-12-09 (P15c)" entry
      and the Artifact Hub row says what changed.
  - **Step 2, done differently:** the local database was already empty (no tables: the `pgdata` volume had been
    recreated since P15b's TestSite crawl), so no volume was deleted; `docker compose up -d` ran the migrations. Disk:
    56 GB free, so no pruning.
  - **Step 3: `scripts/demo-live-sites.sh` PASS, 2,189 s (36.5 min), 4 workers.** Every check ok, including **stars
    snapshots for all 136 packages** (P12's 3 failures didn't recur), 0 dead letters, 0 challenges, 0 `/u/` pages,
    every Artifact Hub fetch in the browser, forum depths 0: 48, 1: 552. Rejections: Artifact Hub 3 (no README),
    jenkins.io 1 (no documentation content element). Worker memory max 553 MiB.
  - **Step 4: counts** (a fresh database, so per site = this crawl; blocks counted over all versions):

    | Site | Pages | Documents | Versions | Blocks | Tables | Metrics snapshots | Job time | P12 (2026-12-02) |
    |---|---|---|---|---|---|---|---|---|
    | jenkins-io | 300 (238 × 200, 62 × 301) | **214** | 214 | 21,362 | 304 | 0 | 24.9 min | 300 pages, 182 documents, 21,752 blocks, 277 tables |
    | artifacthub | 146 | 136 | 136 | 2,917 | 68 | 136 | 13.9 min | 136 documents, 2,753 blocks, 68 tables |
    | jenkins-community | 600 (48 listings, 552 topics) | 552 | 552 | 9,269 | 2 | 552 | 36.4 min | 600 pages, 552 documents, 552 versions (554 after the 12-03 re-crawl), 10,284 blocks |
    | **Whole run** | 1,046 | 902 | 902 | 33,548 | 374 | 688 | **36.5 min** | 36.5 min |

    - **jenkins.io: 32 more documents** in the same 300-page budget, with fewer blocks in total: more of the 300 pages
      were documents, and shorter ones on average (62 pages were redirects; 1 rejection). Which pages fill the budget
      depends on the site's links on the day; not analysed further. All 300 tasks succeeded on the first attempt.
    - **Forum: same counts, ~1,000 fewer blocks:** the 48 listing pages are fixed, but the topics they list change
      every day, so this is a different set of 552 topics.
    - **jenkins.io took 24.9 min, not ~5:** its fetches came in bursts (20:25–20:27, then 20:37–20:41) with idle gaps.
      All 4 workers were waiting on the forum's and Artifact Hub's slow rate limits, so jenkins.io tasks waited in the
      queue. This is the known limitation "one slow site can hold up the others" (report, "Limitations"); the whole
      run is still bounded by the forum (600 pages at 0.5 req/s), as in P12.
  - **Verified:** `model_calls` has 0 rows after the crawl (no model call), no crawl task has an `/api/v1/` URL, both
    workers log the `Models:` line, `vector` 0.8.7. `dotnet test` passes (all suites); `SCRAPER_TEST_BROWSER=1`
    browser tests 26/26; `dotnet format --verify-no-changes` clean.
  - **Not changed:** `data/sample/` (re-exported in P20), README and manual-testing (nothing new to test; the browser
    route has no setting), diagrams (no component change).
- **2026-12-10: Closed out.** PR #23 squash-merged into `main` (`8f78fe1`). The plan index shows ✅, the CHANGELOG
  entries moved under `[P15c · M7]`, `CLAUDE.md` ticks P15c, and `docs/STATUS.md` is dated 2026-12-10.
