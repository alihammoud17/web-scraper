# P13: Report (PDF) & narrated video (max 10 min)

- **Date:** 2026-12-03
- **Milestone:** M5 Evaluation & delivery
- **Branch:** `p13-report-video` (from `main` at `7edc8e2`)
- **Goal:** Both deliverables, built from the repo: a report PDF covering the brief's 7 sections, and a narrated video of
  at most 10 minutes. Every claim in them is backed by a file in the repo.
- **Status:** done (report; the video is recorded after Phase 2)
- **Approval:** confirmed via /save-plan (2026-12-03), with two decisions taken during planning: the Blazor wording is
  corrected (the brief states no Blazor preference), and gta.wiki and LibertyCity stay out of the report (no evidence
  in the repo)

## Drift check (read 2026-12-03)
Read: `CLAUDE.md`, `docs/plans/README.md`, ADRs 0001–0017, `docs/compliance/sites.md`, the P3–P12 plans,
`docs/benchmark/`, `data/sample/`, `README.md`, the relevant code, and the brief (the PDF
"Distributed Web Scraper — Phase 1…", which isn't in the repo).

| # | Drift | Effect on P13 |
|---|---|---|
| 1 | **Compliance TODO still open:** `sites.md` has "TODO: verify that the LF terms cover community.jenkins.io"; `data/sample/README.md` repeats it as an "Open point" | Step 2 closes it before any report text is written |
| 2 | **The brief has no Blazor preference.** It says "a framework of your choice", but CLAUDE.md:22, README:140 and ADR 0017 (Rejected alternatives) say "the brief prefers Blazor" | Decided: reword. Step 3 fixes the wording. The report says ADR 0006 (my own P1 choice) picked Blazor and ADR 0017 replaced it |
| 3 | README "How a crawl works" says "ack the task, **then** publish the child tasks". The code does the reverse: commit, mark seen, publish the children (confirmed), **then** ack (`ProcessCrawlTask.cs:101-105`, `CrawlTaskConsumerService.cs:97-126`). ADR 0012 matches the code | Step 3 fixes the README. The report's diagrams follow the code |
| 4 | gta.wiki and LibertyCity aren't recorded anywhere. `sites.md` records Fandom, GTALens, GTACars.net, GTA BOOM, GTA5-Mods, Newswire and Forge | Decided: leave them out. The report lists only the dated entries in `sites.md` |
| 5 | The bodies of ADRs 0001, 0005, 0009, 0010 and 0013 still use GTA or Blazor examples (each has a dated status note) | Not changed: ADRs keep their history. The report uses only the current names |
| 6 | ADR 0015 records head-of-line blocking across sites: Artifact Hub took 12.1 min alone but 47.5 min while sharing the queue. P12 didn't address it | Goes in the report's "Limitations"; the video order allows for it (risk 4) |
| 7 | P12 is merged (PR #11), but its entries are still under CHANGELOG `Unreleased` | Step 1 closes out P12 |
| 8 | There is no Pandoc, mermaid-cli or Typst on the machine. Docker, Node 26 and uv are installed | Decision 2: the PDF is built with Docker images |
| 9 | The README architecture diagram says "current as of P11"; P12 and P13 add no component | Left as it is |
| 10 | The demo scripts restart the workers with short timeouts (e.g. a 2 s attempt timeout) | Failure demos never run during a live crawl (risk 3) |
| 11 | The repo is public, CI is green on `main`, and the remote is `github.com/alihammoud17/web-scraper` | The "Repository link, CI passing" deliverable is met |

## Steps (one commit each; every commit updates `docs/CHANGELOG.md`)

- [x] **1. `docs: close out P12 and add the P13 plan`**
  - CHANGELOG `Unreleased` becomes `[P12 · M5] Benchmark & sample data: 2026-12-03 (PR #11)`, followed by a new empty
    `Unreleased`.
  - Plan index: P13 🔄 with a link to this file.

- [x] **2. `docs(compliance): close the forum licence TODO and re-check the sites`**
  - **Forum licence:** read community.jenkins.io's footer, `/about` and `/faq`, the page `/tos` redirects to,
    jenkins.io's community page that links the forum, and the scope clause of the LF Terms of Use. Record the evidence
    and the date in `sites.md`.
    - (a) **The terms cover the forum:** remove the TODO, and remove the "Open point" in `data/sample/README.md`.
    - (b) **They don't, or it stays unclear:** stop and ask the user. Forum post text would then have no licence, so
      the 552 topics in the public export would have to shrink to metadata and links, as with unlicensed Artifact Hub
      packages. That is the user's decision.
  - **Re-check on the same day:** the three robots.txt files (3 requests) and Artifact Hub's banner for a maintenance
    window. Update the dates in `sites.md`.
  - Done when `grep -n "TODO" docs/compliance/sites.md` finds nothing.

- [x] **3. `docs: correct the Blazor wording and the ack order in the crawl diagram`**
  - CLAUDE.md, README:140 and ADR 0017 get the corrected wording. ADR 0017 also gets a dated Notes entry saying what
    was corrected.
  - README's "How a crawl works" gets the right order: commit, publish the children, ack.
  - The P11 plan's text stays as written (plans are history); the change is recorded in this plan's `## Changes`.

- [x] **4. `feat(scripts): build the report PDF with pandoc and mermaid-cli`**
  - `scripts/build-report.sh` renders every `docs/report/diagrams/*.mmd` to `docs/report/img/*.png` (scale 3).
  - It then builds `docs/report/report.md` into `docs/report/report.pdf`.
  - It prints PASS or FAIL: every diagram rendered, the PDF exists, and `report.md` links no missing image.

- [x] **5. `docs(report): add the diagrams as Mermaid with rendered images`** (`docs/report/diagrams/`)

  | File | Brief section | Source |
  |---|---|---|
  | `architecture.mmd` | 2 (containers, queue, database, cache) | README "What runs" |
  | `code-layers.mmd` | 2 | README "How the code is organised" |
  | `url-lifecycle.mmd` | 2 (a URL's life, with retries and the DLQ) | **New flowchart, taken from the code** (below) |
  | `worker-crash-sequence.mmd` | 3 | ADR 0012's sequence redrawn in Mermaid, including the variant "died after the commit, before the ack" |
  | `data-model.mmd` | 4 | README step 2's ER diagram |
  | `versioning.mmd` | 4 | ADR 0013 (pipeline and versioning) |
  | `task-states.mmd` | 6 | README step 8's state diagram |

  - **`url-lifecycle.mmd`, step by step:**
    1. A link is found and normalised (`NormalizedUrl`).
    2. Checks, in order: in scope and not an excluded path; depth (`ChildDepth`: listing to listing keeps the depth);
       not yet in the job's seen set (Redis); budget reserved (Redis).
    3. It becomes a child `crawl_task` in its parent's transaction. After the commit it is marked seen and published to
       `crawl.tasks`.
    4. A worker takes it. `TryStart` treats a finished task as a duplicate: its children are re-published and the
       message is acked.
    5. robots.txt (Redis cache): disallowed means **Skipped**.
    6. A token from the shared bucket, then the fetch (HTTP or Chromium), with up to 3 retries inside the attempt
       (backoff, jitter, `Retry-After` up to 60 s).
    7. The outcome is classified:
       - 2xx: extract and validate, giving a version or a rejection;
       - 304: the fetch only;
       - 404/410: `removed_at` is set;
       - 3xx: the target becomes a new link;
       - retryable, with attempts left: a `crawl.retry.<tier>` queue (5 s / 30 s / 2 min / 10 min), back to
         `crawl.tasks` when the TTL expires;
       - permanent, or out of attempts: `crawl.dlx` → `crawl.dead` → `dead_letter_entries` → admin
         `POST /dlq/{id}/retry`.
    8. A worker killed before the ack: the broker redelivers the task.
  - **Diagrams shared with the README** (architecture, code layers, data model, task states) are copies; the final
    checklist diffs them against the README.

- [x] **6. `docs(report): capture the fault-tolerance demo output`** (`docs/report/evidence/`)
  - Run `demo-worker-kill.sh`, `demo-timeout.sh`, `demo-429.sh`, `demo-dlq.sh`, `demo-versioning.sh` and
    `demo-browser.sh` on a stack with no crawl running.
  - Save each script's output, with the date and commit, as `<script>.txt`.
  - The report quotes these files, not the README's expected output.

- [x] **7. `docs(report): write the report`** (`docs/report/report.md`, about 15–20 pages)

  | § | Content | Sources in the repo |
  |---|---|---|
  | 0 | Title, repository and video links, one-paragraph summary | README intro |
  | 1 | **Theme and the three sites:** why Jenkins & CI/CD, what each site gives and how it's fetched, concepts as the cross-site key | ADR 0014, README "Target sites", CLAUDE.md site table |
  | 2 | **Architecture** and **a URL's life** | `architecture.mmd`, `code-layers.mmd`, `url-lifecycle.mmd`; ADRs 0007, 0011, 0012, 0015 |
  | 3 | **Worker crash and recovery** | `worker-crash-sequence.mmd`; ADR 0012 (ack after commit, children as outbox, crash-loop guard) |
  | 4 | **Data model:** natural keys, idempotent upserts, versions per content hash, metrics snapshots outside the hash, `removed_at`, blocks, links, concepts, search vector | `data-model.mmd`, `versioning.mmd`; ADRs 0009, 0010, 0013, 0016 |
  | 5 | **Technology choices**, one row per decision, each with one rejected alternative | ADRs (table below) |
  | 6 | **Fault tolerance and benchmark:** the 4 scenarios (expected / observed / mechanism), the rate-limit proof, idempotency tests in CI, graceful stop, bot challenge; then the chart, the results table, where the speedup flattens and why, threats to validity | `evidence/*.txt`, `task-states.mmd`, ADR 0012; `docs/benchmark/README.md`, `scaling.png`, `summary.csv`, `check-rate.txt` |
  | 7 | **Compliance per site:** robots.txt, terms, licences and rate limits (with reasons), the User-Agent with contact, Artifact Hub's sub-request load (about 6 req/s at peak), the maintenance-window rule, licences when republishing; **how the sites were chosen** (below); the **Phase 2 compliance gate** | `sites.md`, `artifacthub-repository-licences.csv`, `data/sample/README.md`, ADRs 0014, 0015 |
  | — | **How the project was planned:** M1–M6 and P1–P14, one line each, linking `docs/plans/README.md`. One plan per step, approved before it was built; ADRs per decision; CHANGELOG | Plan index, CLAUDE.md |
  | — | **Limitations and next steps:** head-of-line blocking across sites, one RabbitMQ node, an unjittered queue delay, browser cost not benchmarked, 3 packages without stars, 9 packages exported as metadata only, autoscaling (P14) | ADR 0015, ADR 0012, benchmark README, sample README |
  | App. A | **Brief coverage checklist** (step 9) | — |

  - **§5 rows:**

    | Decision | Rejected alternative | ADR |
    |---|---|---|
    | .NET | Node.js | 0001 |
    | RabbitMQ | Redis Streams (also MassTransit) | 0002 |
    | PostgreSQL | MongoDB | 0003 |
    | Redis for shared state | locks in Postgres | 0004 |
    | Playwright | Selenium | 0005 |
    | Solution layout | one Infrastructure project | 0007 |
    | Self-issued JWT | Keycloak | 0008 |
    | Hash of cleaned content | hash of raw HTML | 0009 |
    | One row per block | one jsonb per version | 0010 |
    | Redis token bucket | a delay in each worker | 0011 |
    | One retry queue per delay tier | per-message TTL | 0012 |
    | Processing inside the commit | a separate queue | 0013 |
    | Theme switch | a scraping sandbox as Site B | 0014 |
    | Wait for a selector | network idle | 0015 |
    | Postgres full-text search | Elasticsearch | 0016 |
    | **Next.js** | **Blazor** (ADR 0006, replaced) | 0017 |

    Each row comes from an ADR; no choice without an ADR behind it.
  - **§7 "How the sites were chosen":** the Theme history table from `sites.md` (Fandom: terms forbid scrapers;
    GTALens: Cloudflare challenge; GTACars.net: no terms, licence unknown; GTA BOOM and GTA5-Mods: compliant, dropped
    with the theme; Newswire: Terms §2.3 Gen-AI clause; Forge: the operator's `Disallow: /`). Then why the theme
    changed: no compliant JS-rendered GTA site existed.

- [x] **8. `docs(report): add the video script`** (`docs/report/video-script.md`, details in "Video script" below)

- [ ] **9. Record the video, then `docs(report): add the video link and build the PDF`**
  - Rehearse, record and upload the video. Its link goes into the report's §0, the README and the checklist.
  - Run `scripts/build-report.sh` and commit `report.pdf` with it. The PDF is built last, so it carries the video link.
  - Fill in Appendix A, the brief coverage checklist: one row per grading area and per deliverable, giving the
    requirement, where it's shown (report §, video timestamp) and the evidence (file, test, script).

- [ ] **10. `docs: update README, CLAUDE.md and changelog for P13`**
  - **README:** the status sentence; Manual testing "current: P13" and a new **step 15, "Build the report"** (command
    and expected PASS); a Documentation link to `docs/report/`.
  - **CLAUDE.md:** P13 ticked; `docs/report/` and `build-report.sh` added to the layout; the command added.
  - **Plan:** `## Changes` filled in, status done. Index: ✅ with the PR number.

## Video script (in `docs/report/video-script.md`; target 9:30, a 30 s reserve for P14)

**Stack:** the main stack keeps its P12 database (the live crawl of 2026-12-02 and the forum re-crawl of 2026-12-03).
Only segment 1 runs from a fresh clone, in a scratch folder, while the main stack is stopped. That segment is torn down
off camera, and the narrator says when the footage switches stacks.

**Windows:**
- A terminal with two panes: commands on the left, `docker compose logs -f worker` on the right. Font at 18 pt or more.
- A browser with tabs: Web UI `localhost:8081` (admin), a private window (viewer), RabbitMQ `localhost:15672`
  (Queues tab), GitHub Actions (green run), `docs/benchmark/scaling.png`.
- **Never on screen:** `.env` (passwords, and the contact e-mail in the User-Agent).

| Time | Segment | Commands and actions |
|---|---|---|
| 0:00–0:30 | Intro: theme, the 3 sites, what the video shows | README "Target sites"; the green CI run |
| 0:30–1:30 | **One-command start** | `git clone … && cd web-scraper && cp .env.example .env`, then `docker compose up --build -d` (images cached; the wait is cut and the narrator says so), `docker compose ps -a`, `curl localhost:8080/health` |
| 1:30–3:00 | **Crawls of all 3 sites and scaling up** (main stack) | On the dashboard as admin: start `jenkins-io`, `artifacthub` and an incremental `jenkins-community` crawl. Then `docker compose up -d --scale worker=4`: active workers go 2 → 4, the queue length moves, the RabbitMQ queues fill, the worker log shows Chromium navigations for Artifact Hub. Narration: the limits (1 / 0.5 / 0.2 req/s) don't change with more workers |
| 3:00–6:00 | **The 4 failure scenarios**, about 45 s each, recorded once the live crawls have finished | `scripts/demo-worker-kill.sh` (`docker kill` shown; `redelivered=True`; 13/13 pages, 0 duplicates); `scripts/demo-timeout.sh`; `scripts/demo-429.sh` (gaps of about 3 s); `scripts/demo-dlq.sh`, then a retry from the DLQ page in the UI. Waits are sped up, and each script's `RESULT: PASS` is shown |
| 6:00–7:30 | **Incremental re-crawl and version history** | The forum crawl from 1:30 has finished. Crawl detail: most pages answered 304, a few gave new versions. A topic with new replies: version history v1 → v2, the compare view highlighting the new posts, the separate metrics snapshot. Ten seconds on `demo-versioning.sh`'s page (304 adds no version, 410 marks the page removed, it comes back as v3) |
| 7:30–9:00 | **The UI** (the rest of P11's click-through) | As viewer: no Crawls or DLQ, `/crawls` shows 403. Search `withCredentials` with the jenkins.io filter; a document page with a table and highlighted Jenkinsfile code; the source URL; the raw page. As admin: cancel a crawl |
| 9:00–9:30 | Benchmark and wrap-up | `scaling.png`: linear to 4 workers on `testsite-bench`, while the shared rate limit caps real sites. The report link |

**Recording:**
- **Day before:** a full rehearsal, every segment recorded as a fallback take. Each segment's real duration goes into
  the script.
- **Recording day:** check Artifact Hub's banner first. The live crawls run before any demo script (risk 3).
- **Editing:** segments are recorded separately and cut together. Every skipped wait is announced.

**Fallback if a live site misbehaves** (challenge, maintenance, 5xx, too slow):
1. Use the rehearsal take of that segment.
2. Otherwise, show the completed P12 jobs and their data on the dashboard and documents pages, and say on screen and in
   narration "recorded on 2026-12-02/03".
3. For the JS-rendering path, `scripts/demo-browser.sh` on TestSite.
4. For version history, the 2 forum topics that already have v2 (from 2026-12-03), plus `demo-versioning.sh`.

## Tests
No unit, integration or E2E tests are added (no code changes). The plan's verification checks:
- **Step 2:** `grep -n "TODO" docs/compliance/sites.md` finds nothing.
- **Step 4/9 (build check):** `scripts/build-report.sh` prints `RESULT: PASS` (every diagram rendered, the PDF exists,
  no missing image links); `report.pdf` opens with every diagram readable.
- **Step 6 (scripted demos, against the compose stack):** `scripts/demo-worker-kill.sh`, `demo-timeout.sh`,
  `demo-429.sh`, `demo-dlq.sh`, `demo-versioning.sh` and `demo-browser.sh` each end with `RESULT: PASS`; their output
  is saved in `docs/report/evidence/`.
- **Final checklist:** every number in the report matches its source file (benchmark CSVs, `evidence/*.txt`, sample
  README); the diagrams shared with the README match it; CI (existing jobs) is green on the PR.

## Done criteria
- `sites.md` has no TODO, and every site's check is dated during P13.
- The report covers all 7 brief sections plus "How the project was planned" and "Limitations".
- Every §5 row names an ADR and one rejected alternative, and Next.js vs Blazor is worded per drift #2.
- §7 lists the 7 recorded GTA candidates with their reasons, why the theme changed, and the Phase 2 gate.
- `scripts/build-report.sh` prints `RESULT: PASS`, and `report.pdf` opens with every diagram readable.
- Every number in the report matches its source file: benchmark CSVs, `evidence/*.txt`, sample README.
- The video is under 10:00 and shows all six required items: one-command start, crawls of the 3 sites, scaling up, the
  4 failures, an incremental re-crawl with version history, and the UI. Its link works logged out and appears in the
  PDF, the README and Appendix A.
- In Appendix A, every grading area and deliverable is either covered with evidence or explicitly marked as not done
  (the bonus, until P14).
- The diagrams shared with the README match it, and CI is green on the PR.

## Decisions & trade-offs
1. **The report is Markdown in the repo** (`docs/report/report.md`): reproducible, diffable, diagrams as code.
2. **Pandoc with a LaTeX template in Docker** builds the PDF (the `pandoc/extra` image, which includes LaTeX and the
   Eisvogel template), and **`minlag/mermaid-cli` in Docker** renders the diagrams. Both are pinned to exact tags,
   checked with `docker pull` at implementation and recorded in the script. Nothing is installed locally. Fallback if
   the mermaid image has no arm64 build: `npx @mermaid-js/mermaid-cli@<exact version>` with the installed Node 26.
3. **PNG at scale 3, one format** for GitHub and the PDF.
4. **The PDF is committed**, so the graded artifact sits at a fixed path in the repo.
5. **The checklist is an appendix of the report**, not a separate file: the grader reads the PDF, and it keeps one
   source.
6. **The report quotes captured evidence** (`docs/report/evidence/`), not the README's expected output.
7. **Blazor wording corrected** (drift #2) and **only recorded GTA candidates listed** (drift #4), as decided during
   planning.

## Alternatives considered
| Decision | Rejected alternative | Why |
|---|---|---|
| Markdown report in the repo | Word or Google Docs | Not reproducible from the repo; diagrams drawn by hand |
| Pandoc + LaTeX in Docker | Printing HTML through Chromium (`md-to-pdf`) | Weaker table of contents, captions and page breaks; one more npm tool |
| PNG at scale 3 | SVG plus PDF per diagram | Twice the files for a small sharpness gain |
| PDF committed | Building it in CI | Not asked for by the brief; adds a LaTeX image to CI |
| Checklist as a report appendix | A separate `checklist.md` | The grader reads the PDF; two copies would drift |

## Files touched
- **New:**
  - `docs/plans/2026-12-03-p13-report-video.md`
  - `docs/report/report.md`, `report.pdf`, `video-script.md`
  - `docs/report/diagrams/*.mmd` (7) and `docs/report/img/*.png` (7)
  - `docs/report/evidence/*.txt` (6)
  - `scripts/build-report.sh`
- **Changed:**
  - `docs/CHANGELOG.md`, `docs/plans/README.md`
  - `docs/compliance/sites.md`, `data/sample/README.md` (only if outcome a)
  - `CLAUDE.md`, `README.md`
  - `docs/decisions/0017-ui-nextjs.md`
- **Not touched:** `src/**`, `tests/**`, compose, CI, `.env.example` (no new settings), `Claude outputs/`.

## Risks
1. **The forum licence check comes out unclear** (outcome b): the forum text in the public export may need to shrink.
   Step 2 stops for the user's decision.
2. **A live site misbehaves on recording day** (challenge, maintenance, 5xx): the fallback is defined above, and the
   rehearsal takes exist beforehand.
3. **The demo scripts restart workers with short timeouts.** Run during a live crawl, they would time out Artifact Hub
   renders and pollute its data. They run only once no live crawl is in progress.
4. **Head-of-line blocking:** the three live crawls together take up to about 45 min (ADR 0015). Start them first and
   show progress briefly; their results are filmed later.
5. **The 10-minute limit:** each segment has a budget, the rehearsal measures it, and the waits are cut.
6. **Secrets or the contact e-mail on screen:** `.env` is never opened; the User-Agent is described, not shown.
7. **Copied diagrams drift from the README:** the final checklist diffs them.
8. **mermaid-cli or Pandoc images fail on arm64:** fall back to `npx` for mermaid; Pandoc publishes arm64 images.
9. **P14 lands after the report:** P14 must then update §6, "Limitations" and Appendix A, rebuild the PDF, and use the
   30 s reserve for a video segment.
10. **Losing the P12 database** (a `down -v` by mistake) would lose the real forum versions. The fresh clone runs in a
    separate folder with its own volume, and the main stack is only ever stopped.

## Out of scope
- Code, test, compose or CI changes.
- Autoscaling (P14).
- Re-running the benchmark or the export.
- gta.wiki and LibertyCity (no evidence in the repo).

## Changes
- **2026-12-03: Step 1, P12 close-out.**
  - The P12 heading also names fix PR #12 (`[P12 · M5] Benchmark & sample data: 2026-12-03 (PR #11, fix PR #12)`),
    because the browser-deadline fix in `Unreleased` was merged as PR #12 during P12, the same way P11's heading names
    its fix PR #10.
- **2026-12-03: Step 3, Blazor wording and ack order.**
  - Committed before step 2: step 2 waits for the user's decision on the forum licence (outcome b, "unclear"), and
    step 3 doesn't depend on it.
  - README's crawl diagram gained a step "mark the child URLs seen" (Redis) between the commit and the publish, since
    that's what `CompleteAsync` does; the publish is labelled "(confirmed)".
  - ADR 0017 had no Notes section; one was added for the dated correction.
- **2026-12-03: Step 4, build script.**
  - **Pandoc image: `pandoc/extra:3.14.0-ubuntu`, not the Alpine `pandoc/extra`.** The Alpine image is amd64 only, and
    on this Apple-silicon machine Pandoc was killed under emulation (exit 137, even for `--version`). The Ubuntu variant
    has an arm64 build and includes the same LaTeX and Eisvogel template. Risk 8 had assumed the reverse (mermaid
    without arm64); mermaid-cli 12.0.1 has an arm64 build, so the `npx` fallback wasn't needed.
  - mermaid-cli runs as the image's own user: with `-u <uid>` Chromium doesn't start (no home directory). The script
    deletes the core dump a Chromium crash leaves in the mounted folder.
  - `--syntax-highlighting=idiomatic` instead of `--listings` (deprecated in Pandoc 3.14; same LaTeX listings output).
  - Report sections are numbered in their headings (§0–§7 match the brief), so `--number-sections` isn't used.
  - Verified with a throwaway diagram and report: `RESULT: PASS`, PDF with the image, a table and a code block.
- **2026-12-03: Step 5, diagrams.**
  - **`url-lifecycle` follows the code's check order:** depth (`ChildDepth`), then scope and excluded paths, then the
    seen set, then the budget (`ProcessCrawlTask.ChooseChildrenAsync`); the plan listed scope before depth. The four
    checks are one box, not four diamonds, so the chart fits a page.
  - **`versioning` follows `PostgresCrawlStore.WriteDocumentAsync`:** row lock → metrics snapshot → "newest fetch?" →
    "version with this hash?". An older fetch committing late adds its metrics snapshot but no version change.
  - **Added `docs/report/mermaid-config.json`** (passed with `-c` by `build-report.sh`): wider text wrapping, so tall
    flowcharts shrink from 2.4–2.6 to 1.3–2.1 height/width without changing the copies shared with the README.
  - Verified: `build-report.sh` renders all 7; the 4 shared diagrams are byte-identical to the README blocks; the 3 new
    ones were checked by eye against the code.
- **2026-12-03: Step 2, forum licence: outcome (b), unclear; the user chose "metadata and links only".**
  - Evidence (read 2026-12-03): the forum's footer, `/about`, `/faq` (→ `/guidelines`), `/tos` (→ the Jenkins Code of
    Conduct on jenkins.io), `jenkins.io/chat/` and the LF Terms of Use. The forum never names or links the LF terms;
    their scope is "Linux Foundation websites"; the forum runs on Discourse's hosting with Jenkins project admins. So
    the CC BY 3.0 for user submissions can't be shown to apply. Recorded in `sites.md`.
  - The plan stopped for the user, as written. Decision: the public export carries forum topics as metadata and links
    only, the same rule as the 9 unlicensed Artifact Hub packages; the TODO is closed with that decision.
  - **Extra, not in the plan:** `scripts/export-sample.sql` and `export-sample.sh` changed (forum attribution, no blocks,
    no post-author list, a new notice; optional site arguments; a check that no forum document has text), and
    `data/sample/jenkins-community.json` was re-exported with `scripts/export-sample.sh jenkins-community` (only that
    file: the demo runs of step 6 had added TestSite versions, which a full re-export would have picked up). The plan's
    "Out of scope: re-running the export" is overridden by outcome (b), which the plan itself foresaw. `export-sample.sh`
    passed: 182 / 127 full documents, 552 forum documents with no text, 3 multi-version documents.
  - Also updated: `data/sample/README.md` (table, licence section, the "Open point" removed), the Phase 2 gate, README
    step 14.2 and CLAUDE.md's site table (which said "Posts CC BY 3.0 (LF terms)").
  - Re-check: robots.txt of the three sites unchanged (forum identical to its fixture); Artifact Hub's `artifacthub:motd`
    shows a KubeCon notice, no maintenance window.
  - `grep -n "TODO" docs/compliance/sites.md` finds nothing.
  - Committed after steps 3–5 (they didn't depend on the answer).
- **2026-12-03: Step 6, demo evidence.**
  - Run 10:49–10:51 UTC on commit `c9de61a` (docs-only changes since `main` `7edc8e2`, so the images matched), no crawl
    running. All six PASS: worker kill 13/13 pages, 0 duplicates, `redelivered=True`, graceful stop ran its task once;
    timeout 1 attempt with 3 requests, then dead letter after 2 × 4 tries; 429 gaps 3.0 s; DLQ after 4 attempts, 401
    without a token, 202 retry, Succeeded; versioning 200 → v2 → 304 → 410 removed → v3; browser 5 pages only after
    rendering, 0 image requests, challenge dead-lettered after 1 request.
  - Colour codes stripped; the files hold no token, password or e-mail (grepped).
- **2026-12-03: Step 7, the report.**
  - 21 pages as PDF (the plan said about 15–20), sections §0–§7 plus "How the project was planned", "Limitations" and
    Appendix A (a stub until step 9). The video link is the placeholder `VIDEO_LINK_PENDING` until step 9.
  - **§7 follows step 2's decision:** the forum's licence is "none stated", and its export is metadata and links only.
    The Phase 2 gate is quoted as amended. Not planned: a "Licences limit the export" item in Limitations.
  - **§5 reasons are quoted from the ADRs.** Two plan rows were reworded to match them: 0010 rejects "the whole block
    list as one `jsonb` column per version", and 0016 rejects "an external search engine (Elasticsearch, …)".
  - Facts checked against the code while writing: `NormalizedUrl`'s canonical form, `PageFetch` columns (headers,
    validators, raw HTML), the session cookie flags (`httpOnly`, `secure`, `sameSite=lax`), the CI service containers
    (Postgres, RabbitMQ, Redis) and the default retry settings (5 attempts; 5 s, 30 s, 2 min, 10 min).
  - **Build script changes:** `docs/` is mounted instead of `docs/report/`, so the report can show
    `docs/benchmark/scaling.png` without a copy. `--syntax-highlighting=idiomatic` was dropped: LaTeX listings failed on
    `←` in inline code. The report's front matter sets DejaVu Sans / Sans Mono, the image's only fonts, which cover
    `→ ≤ × ·`. Two tables got wider first columns after a look at the rendered pages.
- **2026-12-03: Step 8, video script.**
  - Follows the plan's table. Added: narration points per segment, a "Real" column for the rehearsal timings, and an
    "After recording" checklist.
  - **New rule from step 2:** forum post text has no stated licence, so forum topics are shown briefly with their URL
    and never scrolled or zoomed. The full-text compare view uses the TestSite document from `demo-versioning.sh`.
  - The crawl detail page shows task counts, not status codes, so the 304 figure is given in the narration (from
    `data/sample/README.md`), not shown as a UI claim.
- **2026-12-03: Steps 9 and 10, the parts that don't need the video, done ahead of the recording.**
  - Appendix A is filled in with the planned segment times from `video-script.md`, marked `VIDEO_TIMES_PENDING`, and
    the link placeholder `VIDEO_LINK_PENDING` stays in §0 and Appendix A. The rows follow the brief's areas as the
    plan and the report sections list them.
  - README (status, Manual testing "current: P13", new step 15, Documentation row) and CLAUDE.md (layout, commands)
    are updated now because they're already true. P13 stays unticked in CLAUDE.md, and the plan stays in-progress,
    until the video is recorded and linked.
  - Still to do (needs the user): rehearse and record the video, upload it, then replace both placeholders (report §0
    and Appendix A, and add the link to the README), fill in the real times, run `scripts/build-report.sh` and commit
    `report.pdf`; then tick P13, set this plan to done and add the PR number.
- **2026-12-03: The video moves to after Phase 2; the report is rewritten in plainer language.**
  - **The user's decision:** the report alone is enough for Phase 1, and the video will be recorded once Phase 2 is
    finished (about two weeks later). `docs/report/video-script.md` stays as it is (only its "After recording" line
    no longer names the removed placeholder). Step 9's recording and the video's done criteria move with it.
  - **Report rewrite (user request):** the same content, structure, diagrams and numbers, in shorter, plainer
    sentences with less jargon (for example "confirm" for "ack", "safe to repeat" for "idempotent", rates as "1 page
    load every 5 s"). §0 and Appendix A now say the video comes after Phase 2 instead of `VIDEO_LINK_PENDING`, and
    Appendix A drops its video-time column. 23 pages.
  - `scripts/build-report.sh`: `RESULT: PASS`; every page checked by eye. `report.pdf` is committed.
  - P13 is ticked in CLAUDE.md and marked done in the index, with the video noted as after Phase 2. The PR number
    is added when the PR is opened.
