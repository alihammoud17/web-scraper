# Video script (P13, autoscaling segment added in P14)

**The Phase 1 video: the crawler.** Phase 2 (RAG) has its own video: [`video-script-phase-2.md`](video-script-phase-2.md).
The commands to paste, segment by segment: [`video-commands.md`](video-commands.md).

**Target: 10:00**, the limit: the 30 s reserve now holds the P14 autoscaling segment (9:00–9:30). If the rehearsal runs
long, cut the UI segment first. Recorded
segment by segment and cut together; every skipped wait is announced in a caption. The **Real**
column is filled in at the rehearsal, the day before recording.

**A silent video with captions** (narration isn't required, the instructor confirmed on 2026-12-14). The narration
column becomes on-screen text, one caption per point and a title card per segment, at most 2 lines of 42 characters.

**Recorded by scripts** (P20 part 4; the instructor accepts a video recorded by an AI agent, and its first card says
so): `scripts/video/phase-1.json` plays the segments below as browser shots (Playwright), terminal shots (VHS) and
stills, and `uv run scripts/video/video.py record phase-1`, then `build phase-1`, gives the video with the captions
drawn in and writes [`video-captions.srt`](video-captions.srt) from them. The captions' words live in the shots
(`src/Scraper.Web/video/phase-1.video.ts`, `scripts/video/tapes/p1-*.tape`); numbers that change between crawls (304s,
versions) are read from the database while recording. How to run it: `video-commands.md`, "Recording with scripts".

## Before recording

- **Stacks.** The main stack keeps its database: the live crawls of 2026-12-09 and 2026-12-14 (the P12 crawls of
  2026-12-02/03 are no longer in it). **Never `docker compose down -v` on it.** Only segment 1 runs from a fresh clone, in a scratch folder (its own
  compose project and volume), while the main stack is *stopped* (`docker compose stop`, never `down -v`). Segment 1
  is torn down off camera, and a caption says when the footage switches stacks.
- **Artifact Hub first:** look at its banner (the `artifacthub:motd` meta tag of the home page). If a maintenance window
  is announced for the recording time, don't crawl it: use fallback 2.
- **Order on recording day:** the live crawls (segment 2) run **before** any demo script. The demo scripts recreate the
  workers with short timeouts (e.g. a 2 s attempt timeout), which would time out Artifact Hub renders mid-crawl.
- **Windows:**
  - A terminal with two panes, font at 18 pt or more: commands on the left, `docker compose logs -f worker` on the
    right.
  - A browser with tabs: Web UI `http://localhost:8081` (signed in as admin), a private window (viewer), RabbitMQ
    `http://localhost:15672` (Queues tab), the green GitHub Actions run, `docs/benchmark/scaling.png`.
- **Never on screen:** `.env` (passwords, the session secret and the contact e-mail in the User-Agent). Describe the
  User-Agent; don't show it. Passwords are typed in the login form, never echoed in the terminal.
- **Forum text on screen:** the forum states no licence for its posts (`docs/compliance/sites.md`, 2026-12-03). Show
  forum topics briefly, with the topic's URL visible, and never scroll through or zoom on post text. For a full-text
  compare view, use the TestSite document from `demo-versioning.sh`.

## Segments

| Time | Real | Segment | On screen | Narration (key points) |
|---|---|---|---|---|
| 0:00–0:30 | | **Intro** | README "Target sites"; the green CI run on `main` | A distributed crawler for Jenkins & CI/CD content in .NET 10. Three real sites: jenkins.io (static), Artifact Hub (JavaScript-rendered, headless Chromium), the Jenkins forum (paginated, 500+ pages). What the video shows: one-command start, the three crawls and scaling up, four failures, an incremental re-crawl with versions, the UI |
| 0:30–1:30 | | **One-command start** (fresh clone, scratch folder) | `git clone https://github.com/alihammoud17/web-scraper && cd web-scraper && cp .env.example .env` (filled in off camera), `docker compose up --build -d` (images cached; the wait is cut and announced), `docker compose ps -a` (migrator exited 0, the rest up), `curl localhost:8080/health` | One command starts PostgreSQL, Redis, RabbitMQ, the migrator, the API, the workers (the autoscaler brings them to two), the web UI and the local test site. `/health` is the only anonymous endpoint: it reports each dependency, the active workers and the queue length. "Now back to the main stack, which holds the crawled data" |
| 1:30–3:00 | | **Crawls of all 3 sites and scaling up** (main stack) | Dashboard as admin: start `jenkins-io` (Full), `artifacthub` (Full) and `jenkins-community` (**Incremental**). The queue fills and the **Autoscaling** panel shows `Workers 2 → 4` (or, with the autoscaler stopped, `docker compose up -d --scale worker=4 worker`): active workers 2 → 4 on the health line, the queue length moves, RabbitMQ's `crawl.tasks` fills, the right pane shows Chromium navigations for Artifact Hub | Workers are stateless, so scaling is one command. Each site has its own rate limit: jenkins.io 1, the forum 0.5, Artifact Hub 0.2 requests per second, in a Redis token bucket shared by every worker: more workers never mean more load on a site. Artifact Hub is rendered in Chromium; one navigation costs one token. The forum crawl is incremental: it asks with `If-None-Match`, so unchanged topics answer 304. "These crawls take up to 45 minutes together; we come back to them" |
| 3:00–6:00 | | **The 4 failure scenarios** (about 45 s each, once the live crawls have finished) | `scripts/demo-worker-kill.sh` (the `docker kill` line, `redelivered=True`, 13/13 pages, 0 duplicates); `scripts/demo-timeout.sh`; `scripts/demo-429.sh` (request times 0.0, 3.0, 6.0 s); `scripts/demo-dlq.sh`, then **Retry** on the UI's Dead letters page. Waits sped up; each `RESULT: PASS` shown | Kill: a message is acked only after its transaction commits, so a killed worker's task goes back to the queue and another worker redoes it; upserts on natural keys make the redo harmless. Timeout: short hangs are retried inside one attempt, a page that always hangs goes to the dead-letter queue. 429: `Retry-After` is honoured, and every retry still takes a rate-limit token. DLQ: retries move through delay-tier queues, then `crawl.dead`; an admin re-queues the task once the page is fixed |
| 6:00–7:30 | | **Incremental re-crawl and version history** | The forum crawl from 1:30, finished: its crawl detail page (Completed, every task succeeded). A topic with new replies: version history v1 → v2, the separate metrics snapshot (briefly, URL visible). 10 s on `demo-versioning.sh`'s document: 304 adds no version, 410 marks the page removed, it comes back as v3, **Compare** v2 → v3 | The recording's own numbers, read from the database: how many forum pages answered 304, and which topics with new replies became a new version (on 2026-12-03 it was 550 of 600, and 2 topics). Versions are kept per hash of the cleaned content, never the raw HTML. Counters (likes, views, replies, stars) are metrics snapshots outside the hash, so a re-crawl never creates a fake version. Nothing is deleted: a vanished page is only marked removed |
| 7:30–9:00 | | **The UI** | Private window as **viewer**: the dashboard's guide opens by itself (a first visit); **Show me** on one step, then **Got it**. No Crawls or Dead letters, `/crawls` gives 403. Search `withCredentials` with the jenkins.io filter; a document page with a table and highlighted Jenkinsfile code; the source URL; **Raw fetch**. As **admin**: **Stop** a running crawl | The UI is Next.js; its server keeps the API token in an encrypted, HTTP-only cookie, so the browser never sees it. Roles come from the JWT: viewers read, admins start, stop and retry. Search is PostgreSQL full-text search with weighted titles and headings. Documents are stored as blocks, so tables stay tables and code stays code: what Phase 2 needs |
| 9:00–9:30 | | **Autoscaling (bonus)** | `scripts/demo-autoscale.sh` part 1 beside the dashboard's Autoscaling panel: the 585-page `testsite-bench` crawl, `Workers 2 → 4`, the queue drains, then back to 2 (`4 → 2`, or `4 → 3 → 2`); the `Scaling worker …` log lines; `RESULT: PASS` (waits sped up, announced) | Every 5 s the autoscaler reads the waiting tasks and runs the same `docker compose --scale` a person would. It adds workers at once but removes them only after the lower count has held for a while, so a dipping queue doesn't make it flap. Removing a worker sends SIGTERM: it finishes and acks its task, so nothing is lost. It holds the Docker socket, which is fine on a laptop, not on a shared server. More workers don't speed up the live sites: their rate limits are the cap |
| 9:30–10:00 | | **Benchmark and wrap-up** | `docs/benchmark/scaling.png`; the report PDF in the repository | On the local benchmark site, 1 → 2 → 4 workers scale linearly (37.3 → 17.8 → 8.7 s for 585 pages). On real sites the shared rate limit is the cap, by design. The report, the evidence and the sample data are in the repository |

## Fallbacks (a live site misbehaves: challenge, maintenance, 5xx, too slow)

1. Use the rehearsal take of that segment.
2. Otherwise, show the completed P12 jobs and their data on the dashboard and documents pages, and add a caption
   "recorded on 2026-12-09/14".
3. For the JavaScript-rendering path: `scripts/demo-browser.sh` on TestSite.
4. For version history: the 2 forum topics that already have version 2 (from the Full crawl of 2026-12-14), plus
   `demo-versioning.sh`.

## After recording

- Upload (unlisted is fine), check that the link works **logged out**, and check the length is under 10:00.
- Put the link in the report's §0 and Appendix A (the "Phase 1" video row) and in the README, with the timestamps above
  (as recorded); the Phase 2 video's link goes in the same places, from `video-script-phase-2.md`. Then run
  `scripts/build-report.sh` once for both and commit `report.pdf`.
