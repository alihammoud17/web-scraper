# P6: Alignment

- **Date:** 2026-11-28
- **Milestone:** M2 Distributed crawl core
- **Branch:** `p6-alignment` (from an up-to-date `main`)
- **Goal:** Apply the new P/M numbering everywhere, close out P5, add a fast benchmark site so the 1/2/4-worker
  benchmark (P11) can show a speedup, and settle the compliance values.
- **Status:** done (PR #4)
- **Approval:** approved in plan mode (2026-11-28)

## Context
P5 is merged (PR #3, rebase merge, 2026-11-27), but the repo never closed it out. CLAUDE.md:110 still shows
`[ ] M5 (P5)`, and every P5 item is still under `## [Unreleased]` in the CHANGELOG. The planning chat moved to a new
scheme on 2026-11-28: **P = one plan, numbered once across the project; M = a milestone grouping plans by area.** The
repo still pairs them one to one (`M3 (P3)` … `M6+`). Separately, `testsite` is limited to 5 req/s (and the domain caps
every site at 5 req/s), so a 1/2/4-worker benchmark would only measure the rate limit. P6 fixes all of this before
the content pipeline (P7) starts.

## Drift check (read 2026-11-28)
| # | Drift | Fix in P6 |
|---|---|---|
| 1 | P5 is done and merged (PR #3), but CLAUDE.md:110 is unticked and its items are still under CHANGELOG `Unreleased` | Commit 1 (close-out) |
| 2 | Local `main` is 14 behind `origin/main`. P5 landed by rebase, so the SHAs differ but the tree is identical (`634edac…`) | Git hygiene |
| 3 | Local `origin/HEAD` → `origin/p3-domain-model`, but GitHub's default branch is `main` | `git remote set-head origin -a` |
| 4 | **`RateLimit.MaxRequestsPerSecond = 5`** (`src/Scraper.Domain/Sites/RateLimit.cs:7`) and `requests_per_second` is **`numeric(4,2)`** (`SiteConfigConfiguration.cs:35`, max 99.99), so a 200 req/s site can't exist | Commit 3: ceiling 200, column `numeric(6,2)`, guard test for the real sites (decided) |
| 5 | TestSite's `HIT` line has no host (`tools/Scraper.TestSite/Program.cs:19`). `tools/check-rate.sh` and `scripts/lib.sh` `hit_times` read the whole testsite log, so 200 req/s bench traffic would make the 5 req/s proof FAIL | Commit 3: log the Host, and `check-rate.sh` counts only `testsite:8080` |
| 6 | Tree pages answer instantly, so 1 vs 4 workers would measure our own DB/queue overhead | Benchmark crawls `/delay/50/tree/<key>` (decided). Relative links keep the prefix (`Program.cs:23`) |
| 7 | `StartCrawl.cs:42` tells API users the Playwright fetcher "arrives in P6" | → P8 |
| 8 | ADR 0010:46 says the upsert write paths are "(P4)". They landed in P5 | → P5 |
| 9 | The P3 plan header still says "done (changes not committed yet)", though it was merged in PR #1 | → "done" |
| 10 | No plan index. CLAUDE.md:111 `M6+` lumps parsers, Playwright and pagination together | `docs/plans/README.md` + new milestone list |
| 11 | `sites.md` still has rate TODOs and an unread Rockstar ToS. GTA5-Mods terms were only skimmed | Commit 4 |
| 12 | The `save-plan` skill isn't in this session's skill list (the P3 plan notes that the user types `/save-plan`) | After approval: you type `/save-plan`. If that's not possible, I write this file to `docs/plans/2026-11-28-p6-alignment.md` |

## Git hygiene (commands for approval; run in this order before commit 1)
```bash
rm .git/stale-maintenance-lock-from-claude          # 0-byte leftover, no git process uses it
git switch main
git pull --ff-only origin main                      # 14 commits, fast-forward to 983bac6 (P5 as rebased)
git remote set-head origin -a                        # origin/HEAD -> origin/main (GitHub default)
git branch --merged main                             # review: docs/readme-reorg
git cherry origin/main p5-queue-workers              # all "-" = patch-equivalent (checked: 0 unmerged for p3/p4/p5/docs)
git branch -d docs/readme-reorg p3-domain-model p4-crawl-core p5-queue-workers
git switch -c p6-alignment
```
- `-d` (not `-D`): p3/p4/p5 are fully merged into their upstreams (`origin/p*`), and `docs/readme-reorg` is merged into
  `main`, so git allows the safe delete. If git refuses any of them, stop and report.
- Optional, outward-facing, **only if you say so**: `git push origin --delete p3-domain-model p4-crawl-core p5-queue-workers`.

## Steps (one commit each; each updates `docs/CHANGELOG.md`)
- [x] 1. `docs: close out P5 in changelog and milestones`
- [x] 2. `docs: apply P/M numbering scheme and add plan index`
- [x] 3. `feat(testsite): add testsite-bench profile for the worker benchmark`
- [x] 4. `docs(compliance): settle rate limits and record terms of use`

The close-out comes **first** (not after the numbering, as in your list). That way `Unreleased` holds only P5 items
when they're moved, and P6's own entries start in a clean `Unreleased`.

### 1. Close out P5
- CHANGELOG: rename the current `## [Unreleased]` to `## [P5 · M2] Queue, workers and fault tolerance: 2026-11-27 (PR #3)`,
  and add a new empty `## [Unreleased]` above it.
- CLAUDE.md:110: tick P5 (the line is fully rewritten in step 2 anyway).
- CHANGELOG entry (new Unreleased → Changed): "P5 closed out: its items moved to `[P5 · M2] … (PR #3)`."

### 2. Numbering scheme
- **New `docs/plans/README.md`** (plan index):
  - The table with M1–M6 and P1–P13. Each row has a status (✅ done / 🔄 in progress / ⏳ planned) and a link to the
    plan file when one exists (P3, P4, P5, P6).
  - Note: P1 and P2 were run before plans were saved as files. Their record is the CHANGELOG sections
    `[P1 · M1]` and `[P2 · M1]` (commits up to the M2 skeleton, 2026-11-23) and ADRs 0001–0009.
  - Rule: new plans are named `YYYY-MM-DD-pN-<slug>.md`, and their header has a `- **Milestone:** Mx <name>` line.
    Existing file names stay as they are.
- **Plan headers:** add `- **Milestone:** M2 Distributed crawl core` after `Date` in the P3, P4 and P5 plans. P3 status → `done`.
- **P5 plan `## Changes`:** add `- **2026-11-28: renumbered (P6 alignment).**`: the parsers and processing it calls "P6"
  are now **P7**; the Playwright fetcher and pagination-aware depth are now **P8**.
- **CLAUDE.md:**
  - Replace the `## Milestones` list with M1–M6, each listing its plans with ticks
    (P1–P5 `[x]`, P6 `[ ]` until merged, P7–P13 `[ ]`), and a link to `docs/plans/README.md`.
  - Line 40: "Playwright (empty in M2)" → "Playwright (empty until P8)".
  - Layout: add `docs/plans/README.md`.
  - Plan-changes rule: also mention the `Milestone:` header line.
- **CHANGELOG:**
  - Add a **Numbering** note under the intro: "On 2026-11-28 labels changed to P (one plan, numbered once) and
    M (milestone grouping plans by area); see `docs/plans/README.md`. Older headings and entries were relabelled."
  - Headings: `[M4 / P4]` → `[P4 · M2]`, `[M3 / P3]` → `[P3 · M2]`, `[M2] Skeleton` → `[P2 · M1] Skeleton`,
    `[M1] Planning` → `[P1 · M1] Planning`.
  - Body lines with old labels, reworded without changing what they say: 62 "M4 closed out" → "P4 closed out";
    66 "status names M5 (P5)" → "status names P5"; 111–112 → "P3 closed out … CLAUDE.md milestones updated for P4";
    114 "names M4 (P4)" → "names P4"; 152 "(M3 = P3)" → "(P3)"; 154 "(M3 / P3) instead of M2" → "(P3) instead of P2".
- **README.md:** line 6 → "**Status:** Phase 1, P6 alignment (M2 Distributed crawl core): …" with the same summary plus
  "a fast benchmark site". Line 134 "(P6)" → "(P7)". Manual testing "current:" → P6.
- **ADRs:** 0010:46 "(P4)" → "(P5)". 0008:3 "later milestone" → "P9 (M4 Serving)". ADR 0011:52 "frontier (P5)" is correct; no change.
- **Code:** `StartCrawl.cs:42` message "arrives in P6" → "arrives in P8" (`StartCrawlTests.cs:45` asserts only the type).
  `CrawlEndpoints.cs:7` and `.env.example:12` "later/auth milestone" → "P9".
- CHANGELOG entries: Added "plan index `docs/plans/README.md` …"; Changed "labels moved to the P/M scheme across CLAUDE.md,
  README, CHANGELOG, ADRs 0008/0010, plan headers and the StartCrawl message".

#### Old-label hits (from `git grep`, 2026-11-28)
| File:line | Text | Action |
|---|---|---|
| CLAUDE.md:40 | `empty in M2` | → `empty until P8` |
| CLAUDE.md:106–111 | `M1:` … `M5 (P5)`, `M6+` | Replaced by the new list |
| README.md:6 | `Milestone 5 (P5)` | → P6 / M2 |
| README.md:134 | `parsers (P6)` | → P7 |
| docs/CHANGELOG.md:62, 66, 79, 111–112, 114, 129, 152, 154, 162, 177 | `M4 closed out`, `M5 (P5)`, `[M4 / P4]`, `M4 (P4)`/`M5+`, `[M3 / P3]`, `M3 = P3`, `M3 / P3 … M2`, `[M2]`, `[M1]` | Relabelled (above) |
| docs/decisions/0010:46 | `write paths (P4)` | → P5 |
| docs/decisions/0008:3 | `later milestone` | → P9 |
| src/Scraper.Application/Crawling/StartCrawl.cs:42 | `arrives in P6` | → P8 |
| src/Scraper.Api/CrawlEndpoints.cs:7, .env.example:12 | `later milestone` / `auth milestone` | → P9 |
| docs/plans/…p3…:12, 35, 36, 38 | `M2 left …`, quoted old CLAUDE.md text `M3+`, `M4+`, `Milestone 3` | **Kept** (historical record that quotes old text) |
| docs/plans/…p4…:17, 45–47, 60 | `close out M3`, `M4+`, `M5+`, `M6`, `Milestone 3` | **Kept** (historical) |
| docs/plans/…p5…:29, 50, 51, 56, 314, 315, 318 | `close out M4`, `M4 unticked`, `P6` (×4), `auth milestone` | **Kept**; covered by the new Changes line |
| `P5.1` | none | — |

The three earlier plans are left as written: rewriting quoted drift tables would falsify them. The index note and the
P5 Changes line explain the renumbering.

### 3. Fast benchmark profile (`testsite-bench`)
**Why a separate host, not a toggle:** `SiteCatalog` keys sites by `BaseUrl.Authority` (`SiteCatalog.cs:52`).
`HttpFetcher` refuses authorities that aren't in `sites`, and the Redis token bucket and the robots.txt cache are per
authority (ADR 0011). A second authority for the same container therefore gets its own row, its own rate limit, its
own bucket and its own robots.txt cache, with **no new code path**. Both profiles exist side by side: the 5 req/s
politeness proof can't be broken by a leftover flag, there's no restart or cache expiry (catalog cache 5 min), and it
stays visible in data (`select * from sites`). A toggle would need a mutable rate limit, invalidation of the in-memory
catalog in every worker, and could leave `testsite` fast by mistake during a politeness demo.

- **Domain** `RateLimit.cs`: `MaxRequestsPerSecond` 5 → **200**. The doc comment says the ceiling only blocks absurd
  values, and the real-site guard is now a test.
- **Persistence:** `SiteConfigConfiguration` `HasPrecision(4, 2)` → `(6, 2)`. `SiteSeed.All` adds
  `Site("testsite-bench", "Scraper Test Site (benchmark profile)", "http://testsite-bench:8080/", [], FetchMode.Http, 200m, maxDepth: 3, maxPages: 1000)`
  with a comment (same container, network alias; only for the worker benchmark).
- **Migration `AddTestSiteBenchProfile`:** `ALTER COLUMN requests_per_second TYPE numeric(6,2)` + insert the
  `testsite-bench` row (EF `HasData`). Raising the precision is lossless.
- **Compose:** the `testsite` service joins `default` with `aliases: [testsite-bench]`. There's no second container,
  so one HIT log covers both.
- **TestSite:** the HIT line becomes `HIT <time> <host> <path><query> <user-agent>`. Field 1 (time) stays where it is,
  so `hit_times` keeps working, and the user agent stays last. Update the comments at the top of `Program.cs` and in
  `check-rate.sh`.
- **`tools/check-rate.sh`:** counts only lines with ` testsite:8080 ` (plus the crawler UA), so bench traffic is ignored.
- **`scripts/lib.sh`:** `start_crawl <url> [siteId=testsite]`.
- **`scripts/benchmark-tree.sh [workers=4] [profile=testsite|bench]`:**
  - `testsite` (default) keeps today's behaviour, so README step 8 stays valid.
  - `bench` crawls `http://testsite-bench:8080/delay/50/tree/<key>` with siteId `testsite-bench`.
  - Prints the worker count, the profile and pages/s, plus a final line `BENCH workers=N pages_per_s=X` that's easy to grep.
  - The same checks as today: 585 tasks, all succeeded, 0 duplicates, 585 fetch rows.
- **README:** step 1 migration name → `AddTestSiteBenchProfile`; step 2 sites "4 rows" → **5 rows** (testsite 5 req/s,
  testsite-bench 200 req/s); step 8 table adds the bench rows (1 vs 4 workers); step 9 notes the host filter.
  Services table: `testsite-bench` is internal only (an alias, no host port).
- **CLAUDE.md:** the layout line for `tools/Scraper.TestSite` mentions the bench alias.
- **CHANGELOG:**
  - Added: `testsite-bench` site and compose alias (why: the benchmark needs a site that the rate limit doesn't cap); `benchmark-tree.sh` worker/profile arguments; host in TestSite's HIT log.
  - Changed: `RateLimit` ceiling 5 → 200 with a guard test for the real sites; `check-rate.sh` counts only `testsite:8080`.
  - Database: migration `AddTestSiteBenchProfile` (`numeric(6,2)`, new seed row).
  - Configuration: compose network alias.

### 4. Compliance values (`docs/compliance/sites.md`)
- **Rate column**, with the reasons:
  - GTACars **0.5 req/s** (a small hobby site; half of the "≤ 1 req/s" courtesy rate; ~1000 pages in about 35 min).
  - Newswire **0.2 req/s, ≤ 200 pages** (a large site, but browser loads are heavy, and robots.txt blocks AI crawlers, so the crawl stays small for Phase 2).
  - GTA5-Mods **0.5 req/s** (behind Cloudflare; gentle, so it never trips a challenge; 884+ listing pages ≈ 30 min).
  - Each value matches `SiteSeed.cs`.
- **Terms read in full** (one fetch each through the web-fetch tool, not the crawler; dated):
  - Rockstar Games Terms of Service (linked from the rockstargames.com footer).
  - GTA5-Mods Terms of Use (linked from its footer).
  - For each one, record the clauses on robots, scraping, automated access, data mining and reuse (quoted briefly, with section numbers) and what that means for us.
- **If a clause forbids automated access:** stop, and report back before changing the site choice (as with Fandom). Don't paper over it.
- **Still open:** anything that can't be confirmed stays `TODO: verify` (e.g. no published rate limit).
- **Seeded sites:** add a `testsite` / `testsite-bench` line (local only, never public).
- **CHANGELOG** (Changed): rate TODOs replaced with the decided values; the terms read in full on 2026-11-28, with findings.

## Files touched
- **New:**
  - `docs/plans/README.md`
  - `docs/plans/2026-11-28-p6-alignment.md` (this plan)
  - `src/Scraper.Infrastructure/Persistence/Migrations/<ts>_AddTestSiteBenchProfile{,.Designer}.cs`
  - `tests/Scraper.Domain.Tests/RateLimitTests.cs`
  - `tests/Scraper.Infrastructure.Tests/SiteCatalogTests.cs`
- **Edited:**
  - `CLAUDE.md`, `README.md`, `docs/CHANGELOG.md`
  - `docs/decisions/0008-auth-jwt.md`, `docs/decisions/0010-content-storage-model.md`
  - the P3, P4 and P5 plans (header; P5 Changes)
  - `docs/compliance/sites.md`
  - `src/Scraper.Domain/Sites/RateLimit.cs`
  - `src/Scraper.Infrastructure/Persistence/Configurations/{SiteSeed,SiteConfigConfiguration}.cs`
  - `ScraperDbContextModelSnapshot.cs`
  - `src/Scraper.Application/Crawling/StartCrawl.cs`, `src/Scraper.Api/CrawlEndpoints.cs`
  - `tools/Scraper.TestSite/Program.cs`, `tools/check-rate.sh`
  - `scripts/lib.sh`, `scripts/benchmark-tree.sh`
  - `docker-compose.yml`, `.env.example` (comment only)
  - `tests/Scraper.Infrastructure.Tests/{ModelTests,RedisRateLimiterTests}.cs`
- **No new settings.**

## Tests
- **Unit, `RateLimitTests`:** 200 is accepted, 200.01 and 0 are rejected.
- **Model, `ModelTests` (no DB):**
  - `HasPendingModelChanges()` is false (existing).
  - New `Real_sites_stay_polite`: the seeded `gtacars`, `newswire` and `gta5mods` sites are each ≤ 1 req/s. This replaces the old 5 req/s cap as the typo guard.
  - New: `testsite-bench` is seeded at 200 req/s with authority `testsite-bench:8080`, and `testsite` stays at 5.
- **Integration, `SiteCatalogTests` (`[PostgresFact]`, a throw-away migrated DB via `PostgresDatabase`):**
  - `FindByAuthorityAsync("testsite:8080")` → `testsite` (5 req/s).
  - `FindByAuthorityAsync("testsite-bench:8080")` → `testsite-bench` (200 req/s).
  - `FindByIdAsync` → each of them.
  - An unknown authority → null.
- **Integration, `RedisRateLimiterTests` (`[RedisFact]`), new `Test_site_profiles_have_separate_buckets`:**
  - Drain `testsite:8080` at 5 req/s.
  - 20 acquisitions on `testsite-bench:8080` at 200 req/s finish in well under 1 s.
  - The next `testsite:8080` token still waits about 200 ms.
- Existing suites stay green, architecture tests included. CI already runs the Postgres and Redis tests.

## Verification
1. `dotnet build` (warnings as errors), `dotnet test` with `SCRAPER_TEST_{REDIS,POSTGRES,RABBITMQ}` set, and `dotnet format --verify-no-changes`.
2. `docker compose up --build -d` → the migrator applies `AddTestSiteBenchProfile`, and `select id, requests_per_second from sites` shows 5 rows.
3. `scripts/benchmark-tree.sh 1 bench` and `scripts/benchmark-tree.sh 4 bench` → both PASS (585/585, 0 duplicates).
   4 workers must reach **≥ 2.5×** the pages/s of 1 worker (expected roughly 10–15 vs 35–50 pages/s with 50 ms latency).
   The numbers go into this plan's Changes section and README step 8.
4. `scripts/benchmark-tree.sh` (default, `testsite`) still PASS at about 4.8 pages/s.
5. Rate proof (README step 9) → `tools/check-rate.sh` PASS, **even after** the bench runs (the host filter).
6. The old-label grep comes back empty:
   ```bash
   git grep -nP 'M[0-9] \(P[0-9]+\)|\[M[0-9]( / P[0-9]+)?\]|\bM[0-9]\+|Milestone [0-9]|\bP5\.1\b|empty in M2|in P6\b|\(P6\)|[Ll]ater milestone|auth milestone' \
     -- . ':!docs/plans/2026-11-26-p3-*' ':!docs/plans/2026-11-27-p4-*' ':!docs/plans/2026-11-27-p5-*' ':!docs/plans/2026-11-28-p6-*' ':!src/Scraper.Web/wwwroot'
   ```
   Then review `git grep -nP '\bM[1-6]\b'` by hand: every hit must use the new meaning (M4 = Serving, M5 = Evaluation, …).

## Done criteria
- Git hygiene is done: `main` matches `origin/main`, the merged local branches are deleted, the lock file is gone, and the work is on `p6-alignment`.
- `docs/plans/README.md` exists. CLAUDE.md, the CHANGELOG headings, README, ADRs, plan headers and code messages use the P/M scheme. The verification grep is empty.
- The CHANGELOG has `[P5 · M2] … (PR #3)` and a fresh `Unreleased` holding only P6 entries.
- `testsite-bench` is seeded by `AddTestSiteBenchProfile`. 1 vs 4 workers shows ≥ 2.5× pages/s. `testsite` is still 5 req/s, and `check-rate.sh` still PASSes.
- `sites.md` has no rate TODOs. Both terms documents are read and recorded. Anything unverified stays TODO.
- Tests, format check and Release build are green locally and in CI. This plan's Changes section records the deviations and the benchmark numbers. Status → `done`.

## Decisions & trade-offs
1. **Separate host alias instead of a toggle:** it reuses the per-authority catalog, bucket and robots.txt cache, and both profiles coexist.
2. **Domain ceiling 200, with the "real sites ≤ 1 req/s" guard moved into a test** (decided). The ceiling still blocks absurd values.
3. **50 ms simulated latency** (decided): crawling is I/O-bound in reality, so the speedup measures distribution, not database overhead.
4. **The close-out comes before the numbering commit**, to keep `Unreleased` clean.
5. **Historical plan text is kept verbatim.** Only headers and a Changes line are added.

## Risks
- **The 4-worker speedup is smaller than expected** (Postgres or the publish path becomes the bottleneck). Then record the real numbers and the bottleneck in Changes. P11 owns the full study.
- **Terms forbid automated access:** stop and report. A site change would be its own decision.
- **Raising the ceiling weakens the domain guard.** Mitigated by the model test. `sites` rows only change through migrations.

## Changes
- **2026-11-28: plan saved and git hygiene done.**
  - The `save-plan` skill wasn't available in the session, so the approved plan was written to this file directly
    (drift #12 fallback), with `Approval: approved in plan mode (2026-11-28)`.
  - Git hygiene ran as listed: lock file removed, `main` fast-forwarded to `983bac6` (= `origin/main`),
    `origin/HEAD` → `origin/main`, and `docs/readme-reorg`, `p3-domain-model`, `p4-crawl-core`, `p5-queue-workers`
    deleted with `-d` after `git cherry` showed 0 unmerged commits each (git warned "not yet merged to HEAD" for the
    three rebase-merged branches, as expected). Remote branches were left in place.
- **2026-11-28: step 1, this plan is committed with the close-out.**
  - The plan file wasn't listed under step 1; it goes into the first P6 commit so the work is traceable from the
    start, with its own CHANGELOG line (as P5 did with its plan).
  - Verified: `git diff` shows only the `Unreleased` rename, the new `Unreleased` section and the P5 tick in CLAUDE.md.
- **2026-11-28: step 2, numbering applied.**
  - Two extra hits beyond the plan's table: `README.md:50` (settings table, "Auth (later milestone)" → "from P9 on")
    and the README Documentation table, which now links the plan index. CLAUDE.md's old "Later: auth, dashboard,
    full-text search" line is dropped: P9/P10 cover it.
  - The Numbering notes in the CHANGELOG and `docs/plans/README.md` mention the old labels without brackets or
    parentheses (`M4/P4`), so they explain the change without matching the verification grep.
  - The CHANGELOG gets a **Fixed** line for ADR 0010 (P4 → P5): it corrects a fact, it isn't a relabel.
  - Verified: the old-label grep from the Verification section returns nothing; the `\bM[1-6]\b` hits (CLAUDE.md
    milestone list, README status, CHANGELOG headings and notes, ADR 0008, plan index) all use the new meanings.
    `dotnet build -c Release` 0 errors, `dotnet test` 249 passed (38 integration tests skipped locally, as usual),
    `dotnet format --verify-no-changes` clean.
- **2026-11-28: step 3, bench profile built and measured.**
  - Migration `20261128212356_AddTestSiteBenchProfile`, as planned (widen `requests_per_second` to `numeric(6,2)`,
    seed `testsite-bench`). EF flags "possible data loss" only for `Down`, which narrows the column back after
    deleting the 200 req/s row; the remaining values (≤ 5) fit. `Down` would fail on purpose (RESTRICT) if jobs
    reference `testsite-bench`.
  - Model tests read the seed data from EF's **design-time model** (`GetService<IDesignTimeModel>()`): `HasData` rows
    aren't kept in the read-optimized runtime model, and the first version of the tests failed with exactly that error.
  - `Test_site_profiles_have_separate_buckets` uses the real authorities (`testsite:8080`, `testsite-bench:8080`) and
    resets their bucket keys before and after, so it shouldn't run while a crawl uses the same Redis. Its timing bound
    is loose (20 bench tokens < 600 ms; the next testsite token ≥ 150 ms after the first).
  - `benchmark-tree.sh` also prints the seconds, and its job timeout went from 600 s to 900 s (a 1-worker run on the
    5 req/s profile would still take only about 2 minutes, but slow machines get room).
  - Verified: `dotnet build -c Release` 0 errors, `dotnet format` clean, `dotnet test` **301 passed, 0 skipped**
    (Redis, Postgres and RabbitMQ variables set). `docker compose up --build -d` applied the migration; `sites` has 5
    rows; both host names resolve to the TestSite container inside a worker.
  - **Benchmark (done criterion ≥ 2.5×):** `benchmark-tree.sh 1 bench` → 39 s and 38 s = **15.0 / 15.4 pages/s**;
    `benchmark-tree.sh 4 bench` → 10 s twice = **58.5 pages/s**, about **3.9×**, tasks spread 143–153 per worker. All
    four runs: 585/585 succeeded, 0 duplicates, 585 fetch rows. Timing is in whole seconds (±1 s on the 10 s run, i.e.
    53–65 pages/s); P11 measures this properly.
  - `benchmark-tree.sh` (default `testsite`) unchanged: 122 s = 4.80 pages/s, PASS. Afterwards the TestSite log held
    2341 `testsite-bench:8080` and 586 `testsite:8080` requests; `check-rate.sh` → PASS (max 5 in any 1 s, 49 in any
    10 s, 4.836 req/s). The same log without the host filter shows 73 requests in one second, so the filter is
    what keeps the proof valid.
- **2026-11-28: step 4, terms read; the plan's stop condition was hit and resolved.**
  - GTA5-Mods: Terms of Use and Privacy Policy read in full through the web-fetch tool (no challenge). No clause on
    automated access or AI.
  - Rockstar: `/legal` is rendered by JavaScript (a plain fetch returned a 24-character shell, and `/legal/terms` is
    a 404), so the Terms were read with **one** headless load, like the P4 Newswire check: a throwaway .NET console in
    `mcr.microsoft.com/playwright/dotnet:v1.65.1-noble` (job scratch directory, not committed), our User-Agent,
    images/fonts/media blocked, HTTP 200, no challenge, about 79 KB of text (version "Last Updated: February 28, 2025").
  - **Stop condition:** §2.3 explicitly prohibits using the Content as source material for Generative AI Tools (Phase
    2 RAG), and §6.4(3) covers information-collecting bots. Work stopped and was reported. **Decided (user, 2026-11-28):
    option A, replace Site B.** Rejected: keeping Newswire without Phase 2 RAG (the "updates" half of the theme would
    never reach Phase 2, and §6.4(3) stays grey), and asking Rockstar for permission (slow, uncertain).
  - Not in the original step 4: CLAUDE.md's site table and P8 line, the README's target-sites table and the plan
    index now say Site B is being replaced. The switch itself (new site, robots/terms/headless check, seed migration,
    ADR 0005's "only Rockstar Newswire" line) is the first step of **P8**, which already owns the Browser fetcher:
    no new plan number. `sites.md` keeps the Newswire row (marked) and adds it to "Ruled out".
  - Also in this commit, from step 2: `docs/plans/README.md` said "introduced on 2026-11-28 (P6)", which the
    verification grep (`\(P6\)`) flags. Step 2 had checked that then-untracked file with a shorter pattern list.
    Reworded to "by the P6 alignment plan".
  - Verified: the old-label grep from the Verification section is empty; `dotnet build -c Release` and `dotnet format`
    clean (docs-only step).
- **2026-11-28: PR #4 CI, flaky bucket-separation test fixed.**
  - The pull_request run of `build-test` failed `Test_site_profiles_have_separate_buckets` with "20 bench tokens took
    631 ms" (bound 600 ms); the push run of the same commit passed. Each limiter wait adds up to 25 ms of jitter, so
    19 waits on a busy runner can exceed the bound: the test was timing a property it should check directly.
  - It now snapshots `ratelimit:testsite:8080` after testsite's token and asserts the hash is unchanged after 20 bench
    tokens (a shared bucket would rewrite its `tokens`/`ts`), plus a loose `< 2 s` bound showing bench runs at its own
    rate (at 5 req/s it would take 3.8 s). Ran 5 times in a row locally: all passed.
- **2026-11-29: closed out.** PR #4 was merged by rebase on 2026-11-28 (`41fdc1d`; same tree as the branch). The
  CHANGELOG's `Unreleased` items moved to `[P6 · M2] Alignment: 2026-11-28 (PR #4)`; CLAUDE.md ticks P6 (milestone M2
  complete) and the plan index marks it done. Committed on `p6-close-out`, as P5's close-out was its own commit.
