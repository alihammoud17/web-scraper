---
title: "Distributed Web Scraper: report (Phases 1 and 2)"
subtitle: "Jenkins & CI/CD automation: jenkins.io, Artifact Hub and the Jenkins community forum"
author: "Ali Hammoud"
date: "2026-12-13"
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

- **Repository:** <https://github.com/alihammoud17/web-scraper> (public; CI passes on `main`).
- **Videos, one per phase (10 minutes at most each):** Phase 1, the crawler: *link added after recording*
  (script: `docs/report/video-script.md`). Phase 2, RAG: *link added after recording* (script:
  `docs/report/video-script-phase-2.md`).
- **Data dump:** the database after Phase 2, without the text we may not publish, attached to the GitHub Release
  `p20-data-dump` (*link added when the release is published*). What it holds and how to restore it:
  `data/dump/README.md` (§14).
- **Sources:** this report is `docs/report/report.md` in the repository. Its diagrams are Mermaid files in
  `docs/report/diagrams/`, and `scripts/build-report.sh` turns everything into this PDF. Each number in the report
  says which file it comes from.
- **Chapters:** §1–§7 are the Phase 1 report (2026-12-03), unchanged except for the architecture figure in §2.1, which
  now shows Phase 2 as well. §8–§14 cover Phase 2.

I built a web crawler for **Jenkins and CI/CD** content, in C# on .NET 10. It runs as several worker containers that
take their work from a shared RabbitMQ queue. The workers keep no state of their own. Shared state lives in Redis:
the rate limit for each site, the URLs already seen, page budgets and cached robots.txt files. All results go into
PostgreSQL.

For each page, a worker:

1. checks robots.txt and waits for its turn under the site's rate limit;
2. downloads the page, retrying if the site is slow or busy;
3. cleans it and extracts its content as structured blocks (headings, paragraphs, lists, code and tables);
4. validates the result and saves it as a new version of the document if the content changed.

A worker confirms a task to the queue only after the result is saved. If anything is written twice, the second write
changes nothing. So a worker can crash at any moment, and no page is lost or stored twice.

The crawler covers three real sites: jenkins.io (static pages), Artifact Hub (a JavaScript app, opened in a headless
Chromium browser) and the Jenkins community forum (a paginated forum with more than 500 pages). An API with two roles
(admin and viewer) serves crawls, documents, versions, failed tasks and full-text search, and a web UI built with
Next.js sits on top of it. The repository also holds scripted failure demos with their recorded output, a benchmark
with 1, 2 and 4 workers, and a sample export of more than 100 documents per site. As the bonus, an autoscaler keeps
between 2 and 4 workers running, depending on how many tasks are waiting in the queue (§6.4).

**Phase 2** adds question answering over the crawled content with plain retrieval-augmented generation (RAG), and
nothing more (§8). Each new version of a document is cut into chunks along its headings, and the chunks are embedded
by `nomic-embed-text` on a local Ollama. `POST /ask` and an Ask page answer a Jenkins or CI/CD question with Claude Haiku
5.5, from at most six excerpts of licensed documents, and cite each one with its URL and licence (§9). Every model call
runs on a worker as a queued job and is a row in a cost ledger. The API never calls a model. On 30 questions checked
against the stored pages, the heading-based chunker found every expected page for single-fact, multi-source and
listing questions, and 69 % of them for multi-hop ones (§11). Haiku answered 22 of the 26 answerable questions
correctly, with no unsupported claim, declined all 4 unanswerable ones, and passed all 8 safety checks, for $0.0166
(§13). A local `qwen3.5:4b` model was nearly as correct but made 5 unsupported claims (§12). §14 covers responsible
AI: injection defences, citation checks, limits, privacy and licences.

# 1 Theme and the three sites

**The theme is Jenkins and CI/CD automation** (ADR 0014). Jenkins is an open-source automation server. Its
documentation, its forum and the CI/CD packages on Artifact Hub (Tekton tasks and pipelines, Argo workflow templates)
cover the same subject from three sides: the reference docs, the questions people ask, and reusable building blocks.

Phase 2 will add question answering over this content (RAG). To make that possible, documents from different sites
are linked by **concepts**. Concepts are Jenkins plugin ids (taken from plugins.jenkins.io links) and CI/CD tools
from a fixed list (maven, docker, kubernetes, git, credentials, …). Simple rules find them (`ConceptTagger`). They are
stored with each version but don't count as content changes (ADR 0014).

| Site | Brief requirement | What it has | How it's fetched |
|----------------------|--------------|----------------------------------|----------------------------------|
| **A: jenkins.io** (`jenkins-io`) | Mostly static HTML | Pages under `/doc/` and `/blog/`: user docs, the Pipeline steps reference and blog posts, with real **tables** and Jenkinsfile **code** | Plain HTTP, **1 request/s**, up to 300 pages |
| **B: Artifact Hub** (`artifacthub`) | JavaScript-rendered | A single-page app: the raw HTML is an empty shell. Tekton tasks and pipelines and Argo templates, each with a README, details and a star count | **Headless Chromium** (Playwright), **one page load every 5 s**, search pages 1–7 as starting points (its pagination uses buttons, not links) |
| **C: community.jenkins.io** (`jenkins-community`) | Paginated, 500+ pages | Discourse topic lists (`/latest?page=N`, `/c/…`, 30 topics each) and the topics themselves (`/t/…`) | Plain HTTP (the HTML Discourse serves to crawlers, **never its JSON API**), **1 request every 2 s**, 600 pages |

Sources: README "Target sites", `docs/compliance/sites.md`, ADRs 0014 and 0015.

**Pagination and depth (ADR 0015).** At first, every link followed counted as one level of depth. With a depth limit
of 1, a forum crawl reached one topic list and its topics: 76 pages in P8's run. Since P9, going from one list page to
the next keeps the same depth (`SiteConfig.ChildDepth`). The crawler can then walk through all the list pages at
depth 0 and pick up their topics at depth 1. The P12 live crawl fetched 600 forum pages (48 lists and 552 topics) in
one run (P12 plan, Changes).

How I chose the sites is mostly a compliance question, so it's covered in §7.

# 2 Architecture

## 2.1 What runs

![Containers, shared state, models and target sites (README "Architecture", current as of P18a: Phase 2 adds Ollama, the Claude API, the `index` and `query` queues, `/search/hybrid` and `/ask`; §9).](img/architecture.png){height=19cm}

Everything runs in Docker Compose and starts with one command (`docker compose up --build -d`):

- **api** (ASP.NET Core, port 8080): issues login tokens, starts and cancels crawls, and serves the data. To start a
  crawl, it saves the job and its first tasks in the database, then puts those tasks on the queue.
- **worker** (2 to 4): takes tasks from the queue, fetches pages, extracts content and saves it. Workers keep
  nothing locally, so adding workers is one command (`docker compose up -d --scale worker=4`), and stopping or killing
  one loses nothing (§3). A worker starts its own headless Chromium only when it gets its first Artifact Hub task.
- **autoscaler**: every 5 s it looks at how many tasks are waiting and sets the number of workers between 2 and 4,
  using the same `docker compose` command (§6.4).
- **web** (Next.js, port 8081): the user interface. It talks to the API from its own server, never from the browser
  (§5).
- **migrator**: sets up the database schema and the two users, then exits.
- **RabbitMQ 4** for the task queue, **Redis 7** for shared state, **PostgreSQL 17** for all stored data.
- **testsite**: a small local site I wrote for the demos and the benchmark. It has robots.txt, a 585-page tree, pages
  that fail on purpose (slow, flaky, hanging, broken), pages that can be edited, and pages whose links only appear after
  JavaScript runs. It runs under four names, each treated as a separate site with its own rate limit.

## 2.2 How the code is organised

![.NET projects and the rule for which may depend on which (README "How the code is organised").](img/code-layers.png){width=95%}

The core projects (Domain and Application) hold the logic and don't depend on any database, queue, browser or web
framework. Infrastructure plugs those in. Only the Worker uses the browser project, so the API image doesn't include
Playwright. The Autoscaler uses Infrastructure only for Redis and RabbitMQ. A test (`ArchitectureTests.cs`) checks these rules on every build (ADR 0007).

## 2.3 A URL's life

![The path of a URL from the moment it's found to its final result. Taken from `ProcessCrawlTask`, `PoliteFetcher`, `RetryPolicy` and ADR 0012.](img/url-lifecycle.png){height=21cm}

1. **Found.** When a page is fetched, its links are put into one standard form (`NormalizedUrl`), so that different
   spellings of the same address count as one. Each link then has to pass four checks, in this order:
   - it isn't too deep;
   - it belongs to the site's allowed area. The forum's user profiles (`/u/`) and its `.rss` and `.md` copies are
     never requested, even though robots.txt allows them;
   - it hasn't been seen before in this crawl (checked in Redis);
   - the crawl hasn't used up its page budget (also in Redis).
2. **Queued.** A link that passes becomes a new task, saved together with the parent page's results. Only after that
   save succeeds is it marked as seen and sent to the queue. If it were marked first and the save then failed, the URL
   would be skipped forever (ADR 0012).
3. **Picked up.** A worker takes one task at a time from the queue. If the task turns out to be finished already, the
   message is a duplicate. The worker re-sends any of that task's child tasks still waiting, and confirms the message.
4. **robots.txt** (cached in Redis for 24 h): if the site doesn't allow the URL, the task is marked skipped and no
   request is made.
5. **Rate limit.** The worker waits for its turn in the site's shared rate limit, which lives in Redis. Every worker
   draws from the same limit, so the site never sees more than its set rate (ADR 0011). Then the page is fetched,
   either over plain HTTP or in Chromium. Short problems are retried up to 3 times in the same attempt, with growing,
   slightly random pauses, and a site's `Retry-After` header is followed up to 60 s. Each retry also waits for its turn.
6. **Result:**
   - **200 OK:** the content is extracted, checked and saved (§4);
   - **304 Not Modified:** only the fetch is recorded;
   - **404 or 410:** the page is marked as removed, but nothing is deleted;
   - **redirect:** the new address is treated as a newly found link, so it goes through the same checks;
   - **a temporary error** (a timeout, 429, a 5xx error, or the database briefly unavailable), with attempts left: the
     task waits in a retry queue (5 s, 30 s, 2 min, then 10 min) and comes back;
   - **a permanent error** (another 4xx, a page that's too large, a bot challenge), or 5 failed attempts: the task goes
     to the dead-letter queue. It's recorded in `dead_letter_entries`, and an admin can send it back with
     `POST /dlq/{id}/retry`.
7. **Done.** All results for the page are saved in a single database transaction. After that, the new tasks go to
   the queue, and only then is the message confirmed.
8. **If the worker dies before confirming,** RabbitMQ gives the task to another worker.

**Why one retry queue per delay (ADR 0012).** RabbitMQ only expires the message at the front of a queue. If retries
with different delays shared one queue, a 10-minute retry at the front would hold up a 5-second retry behind it. With
one queue per delay, all messages in a queue wait the same time, so the one at the front is always the next one due.

# 3 Worker crash and recovery

![A worker is killed in the middle of a task, plus the case where it dies right after saving (ADR 0012).](img/worker-crash-sequence.png){width=100%}

**The basic rule is to confirm a task only after its results are saved, and to make every write safe to repeat**
(ADR 0012).

- **A worker is killed mid-task** (`docker kill`): it never confirmed the message, so when its connection drops,
  RabbitMQ gives the task to another worker and marks it as redelivered. The new worker sees the task was left
  unfinished and starts it again as attempt 2. The site gets a second request for that page, which still waits for
  its turn under the rate limit.
- **A worker dies after saving but before confirming:** the next worker finds the task already finished. The child
  tasks were saved in the same transaction as the parent, so they're safe in the database. The worker sends any that
  are still waiting to the queue, then confirms. Confirming *before* sending the child tasks would have lost every
  page below this one.
- **Nothing is stored twice:** each table has a unique key, such as one fetch per task, one task per URL in a crawl,
  one version per content hash, and one metrics record per task. Every write uses `INSERT … ON CONFLICT`, so running
  a task again changes nothing.
- **A task that keeps crashing its workers** is moved to the dead-letter queue after 5 deliveries (RabbitMQ's delivery
  limit). Normal retries are counted by the application instead, because sending a message to a retry queue resets
  RabbitMQ's count.
- **A normal stop** (`docker compose stop`): the worker stops taking new tasks, finishes and confirms the current one,
  then exits within 25 s, inside Docker's 30 s grace period.

**What I observed** on 2026-12-03 (`docs/report/evidence/demo-worker-kill.txt`): 3 workers crawled a 13-page tree in
which every page takes 2 s to answer. I killed the worker that was processing a task. The crawl still finished: all
13 tasks succeeded, there were 13 fetch records and no duplicate URLs, and the killed task was picked up again by
another worker (attempt count of 2 or more, `redelivered=True`). In the second part, a worker stopped normally finished
its task first; that task ran exactly once.

The same behaviour is covered by integration tests that run in CI against real RabbitMQ and PostgreSQL, for example
`An_unacked_message_is_redelivered_to_another_worker_when_the_first_one_dies`,
`A_message_that_keeps_killing_its_worker_is_dead_lettered_at_the_delivery_limit`,
`A_graceful_stop_finishes_and_acks_the_in_flight_message` (`RabbitMqConsumerTests.cs`),
`Completing_the_same_task_twice_leaves_the_same_rows` (`PostgresCrawlStoreTests.cs`) and
`Completing_the_same_task_twice_stores_one_document_version_and_metrics_row` (`PostgresContentStoreTests.cs`).

# 4 Data model

![The database tables and how they relate (`docs/manual-testing.md` step 2, current as of P11).](img/data-model.png){width=100%}

- **Pages and documents are separate (ADR 0010).** `pages` tracks crawling: one row per site and URL. `documents` holds
  the content of a page, if it has any (list pages don't). `document_versions` stores each distinct version of that
  content, and a saved version never changes. `crawl_jobs` and `crawl_tasks` record each crawl, and `page_fetches`
  records every fetch with its status, headers and raw HTML.
- **Unique keys everywhere:** every table the workers write to has a unique key, and every write is an
  `INSERT … ON CONFLICT`. The code never checks first and inserts second, because two workers could both pass the
  check at the same time.
- **Structured content for Phase 2:** each block (heading, paragraph, list, code or table) is its own row in
  `content_blocks`, in page order. Phase 2 gets real structure, not one long string of text. Fields specific to one
  site go in a `jsonb` column, written only through typed classes.
- **Nothing is deleted:** a page that disappears gets a `removed_at` date, which is cleared if it comes back. Foreign
  keys use `ON DELETE RESTRICT`, so an accidental delete fails instead of removing related rows.
- **Links and concepts** are stored too, because Phase 2 will use them to connect documents.
- **Search (ADR 0016):** each version has a PostgreSQL full-text search vector, with the title weighted highest, then
  headings, then the body (code included). It's computed once, when the version is saved. Results are ranked, and
  matching words are highlighted in short snippets.

## 4.1 Detecting changes and keeping versions

![How a fetched page becomes a document version, inside the task's transaction (ADR 0013, `PostgresCrawlStore.WriteDocumentAsync`).](img/versioning.png){height=19cm}

- **What counts as a change (ADR 0009):** the crawler computes a hash (SHA-256) of the cleaned title, the site
  fields and the blocks. Hashing the raw HTML wouldn't work: ads, timestamps and build ids change on every load, so
  every crawl would look like a new version. Links, dates, concepts and **counters** (forum likes, views and replies;
  Artifact Hub stars) are left out of the hash.
- **Counters get their own records:** each fetch adds one row to `metrics_snapshots`. A re-crawl can update the
  counters without creating a new version.
- **Version numbers:** new content gets the next number. Content seen before (no change, or a change that was later
  undone) reuses its existing version. If two fetches of the same page finish out of order, the older one can't
  replace the newer version.
- **Re-crawls only download what changed:** the crawler sends the `If-None-Match` and `If-Modified-Since` headers. An
  unchanged page answers 304 and only the fetch is recorded. A page that's gone answers 404 or 410 and is marked
  removed.
- **Rejected pages:** if extraction or validation fails, the page and every reason are saved in
  `document_rejections`. A bug in a parser therefore doesn't throw away a good fetch.

**What I observed** (`evidence/demo-versioning.txt`, 2026-12-03, on TestSite): the first crawl creates version 1. I
edited the page, and the next crawl created version 2, keeping version 1. A crawl with no change got a 304 and added
nothing. I deleted the page: it answered 410 and was marked removed, with its versions kept. When I put it back with
new text, it became version 3. On real data, re-crawling the forum 17 h after the first crawl (2026-12-03) found 2
topics with new replies, which became version 2. 550 of the 600 pages answered 304 (`data/sample/README.md`).

# 5 Technology choices

Each choice has its own decision record (ADR) in `docs/decisions/`, with the alternative I considered and why I didn't
pick it.

| Choice | Alternative and why not | ADR |
|--------------------|------------------------------------------------------------|------|
| **C# / .NET 10** | **Node.js:** suggested by the instructor, but I know .NET well and have to defend every part of this alone. .NET also covers background workers, clean shutdown, JWT, OpenAPI and migrations out of the box. Speed isn't the issue: the rate limits set the pace | 0001 |
| **RabbitMQ 4** (quorum queues, dead-lettering) with the plain client library | **Redis Streams:** recovering unconfirmed messages needs hand-written code, and there's no built-in dead-letter queue. I also skipped **MassTransit**: it hides the confirm and redelivery details this report explains, and version 9 is commercial | 0002 |
| **PostgreSQL 17** with EF Core | **MongoDB:** fits document-shaped content, but loses foreign keys for links and versions, and its text search has nothing like PostgreSQL's highlighted snippets | 0003 |
| **Redis** for shared state | **Counters and locks in PostgreSQL:** extra locking and round trips on the main database for every URL, and a rate limiter is awkward to write in SQL | 0004 |
| **Playwright** (in the worker only) | **Selenium:** needs a separate driver, has no automatic waiting, and its .NET support is weaker | 0005 |
| **Project layout:** a separate browser project and a DTO-only contracts project | **One infrastructure project:** every service would ship with Playwright | 0007 |
| **The API issues its own JWTs**, with admin and viewer roles | **Keycloak:** another container and its configuration, just for two roles | 0008 |
| **Hash of the cleaned content**, counters stored separately | **Hash of the raw HTML:** almost every crawl would create a "new version" made of noise | 0009 |
| **One row per content block** | **All blocks as one `jsonb` value per version:** blocks would have no stable id for Phase 2 to cite, and querying single blocks gets awkward | 0010 |
| **One shared rate limit in Redis** | **A pause inside each worker:** 4 workers would send 4 times the rate | 0011 |
| **One retry queue per delay** | **One queue with a different delay per message:** short retries would get stuck behind long ones | 0012 |
| **Extraction in the same transaction as the fetch** | **A second queue for processing:** another queue to run and keep consistent, and a gap where a page is fetched but has no document, with no speed gain | 0013 |
| **Switching the theme** to Jenkins and CI/CD | **Keeping GTA with a practice scraping site as Site B:** not a real site, and it avoids the compliance work | 0014 |
| **Waiting for a specific element** on each site | **Waiting for the network to go quiet:** slow and unreliable on pages that keep making requests | 0015 |
| **PostgreSQL full-text search** | **A separate search engine** (Elasticsearch): another container and another copy of the data to keep in sync, for an amount of data PostgreSQL searches in milliseconds | 0016 |
| **Next.js** for the UI, with the login session kept on its server | **Blazor** (my own first choice in ADR 0006, later replaced): it keeps a live connection open per browser tab, and it has far fewer components and testing tools. The brief leaves the framework open | 0017 |
| **Autoscaling by running `docker compose --scale`** from a container, through the Docker socket | **The Docker Engine API:** outside Swarm it has no "scale", so I would have to copy each worker's settings by hand and keep them in step with the compose file. It needs the same socket | 0018 |

**About the UI (ADR 0017).** When a user logs in, the Next.js server gets the API token and keeps it in an encrypted
cookie that scripts can't read, so the token never reaches the browser. Pages are rendered on the server. The
dashboard refreshes every 5 s and shows crawls, the queue length, the health of each service, active workers and
failed tasks. Admins can also start and stop crawls and retry failed tasks. Search highlights the matching words.
Document pages show tables, highlighted code, counters and a side-by-side comparison of two versions. Viewers don't
see the admin pages (`/crawls` returns 403 for them). The UI's types are generated from the API's OpenAPI file, and a
test keeps that file up to date.

# 6 Fault tolerance and benchmark

## 6.1 Task states

![The states a task goes through (`docs/manual-testing.md` step 8).](img/task-states.png){width=100%}

## 6.2 The four failure scenarios

Each scenario is a script in `scripts/`. It sets up the failure on TestSite, then checks the database and the site's
request log, and prints PASS or FAIL. The **Observed** column quotes the saved output in
`docs/report/evidence/<script>.txt`. The scripts ran on 2026-12-03 at commit `c9de61a` (no code changes since `main`),
with no crawl running.

| Scenario | Expected | Observed | How it works |
|--------------|---------------------------|--------------------------------|---------------------------|
| **A worker is killed** mid-task (`demo-worker-kill.sh`) | No task lost, none stored twice | 13 of 13 tasks succeeded, 13 fetch records, no duplicate URLs; the killed task was redelivered (`redelivered=True`, attempt 2 or more). A normal stop: the task ran once | Confirm after saving, redelivery, writes that are safe to repeat (§3) |
| **Timeout** (`demo-timeout.sh`, 2 s limit per try) | Short hangs are retried; a page that always hangs ends in the dead-letter queue instead of retrying forever | Hangs twice, then answers: succeeded in 1 attempt with 3 requests (at 0.0, 4.3 and 9.5 s). Always hangs: dead-lettered after 2 attempts of 4 tries each, 8 requests, reason `TimeoutRejectedException` | A time limit per try, retries within an attempt, then retry queues, then the dead-letter queue |
| **429 with `Retry-After: 3`** (`demo-429.sh`) | Wait as long as the site asks, then succeed | Requests at 0.0, 3.0 and 6.0 s (429, 429, 200); the task succeeded and the page was saved with 200 | `Retry-After` is followed up to 60 s, and each retry waits for the rate limit |
| **Permanent failure, dead-letter queue, retry** (`demo-dlq.sh`, delays 2/4/8 s, 4 attempts) | Retried with longer and longer pauses, then dead-lettered; an admin can retry it once the page is fixed | 500 errors at 0.0, 2.5, 6.6 and 14.6 s, then dead-lettered ("gave up after 4 attempts: HTTP 500"). `GET /dlq` lists it; a retry without logging in gets 401; `POST /dlq/{id}/retry` as admin gets 202, then the task succeeds and the crawl completes again | Retry queues, the dead-letter recorder, the admin endpoint |

**Other evidence:**

- **The rate limit holds no matter how many workers run.** In the P12 test, 4 workers crawled `testsite` (limit
  5 requests/s) for 123.7 s. `tools/check-rate.sh` read TestSite's own request log: at most 5 requests in any 1 s
  window (6 allowed by the checker), 49 in any 10 s window (51 allowed), 4.794 requests/s on average, and a shortest
  gap of 0.194 s against the expected 0.200 s. Result: PASS (`docs/benchmark/check-rate.txt`).
- **Pages that need JavaScript** (`evidence/demo-browser.txt`): over plain HTTP, the page `/js/1` shows no links. In
  the browser, the crawler finds 5 pages that only exist after the JavaScript runs. All 5 are recorded as browser
  fetches, no images are downloaded (they're blocked), robots.txt is fetched at most once, and the busiest second has
  3 page loads (limit 5).
- **Bot checks are never bypassed** (same file): a bot-check page goes to the dead-letter queue after a **single**
  request, with the reason in the error.
- **Repeat-safety is tested in CI:** the integration tests listed in §3 run on every push against real RabbitMQ,
  PostgreSQL and Redis, along with the browser tests in Chromium (`.github/workflows/ci.yml`).
- **A normal stop:** part 2 of `demo-worker-kill.sh` above, and the stop test listed in §3.

## 6.3 Benchmark: 1, 2 and 4 workers

![Crawl time and pages per minute for each number of workers (`docs/benchmark/scaling.png`).](../benchmark/scaling.png){width=100%}

**How I measured it** (`docs/benchmark/README.md`). Every run crawled the same 585-page tree on `testsite-bench`, a
copy of TestSite with a limit of 200 requests/s and a 50 ms delay on every page. Each run started a new crawl with
fresh URLs, so nothing was cached from the run before. I ran 5 rounds of 1, 2 and 4 workers, mixed in turn, restarted
the workers before each run, and ran a short warm-up crawl first. The time is taken from the database: from the start
of the crawl to the last page fetched. Every run fetched all 585 pages with no duplicates.

| Workers | Runs | Time (s), mean ± SD | Pages/min, mean ± SD | Speedup | Efficiency | Time per page per worker |
|---|---|---|---|---|---|---|
| 1 | 5 | 37.34 ± 0.11 | 940 ± 3 | 1.00 | 1.00 | 63.8 ms |
| 2 | 5 | 17.83 ± 0.09 | 1969 ± 10 | 2.09 | 1.05 | 60.9 ms |
| 4 | 5 | 8.73 ± 0.10 | 4023 ± 44 | 4.28 | 1.07 | 59.7 ms |
| 4 (`testsite`, 5 req/s) | 1 | 120.72 | 291 | | | 825 ms |

Source: `docs/benchmark/summary.csv`. Average CPU of all workers together: 19 %, 36 % and 88 % of one of Docker's 4
CPUs; PostgreSQL stayed at 7–8 %.

**Where the gains stop, and why:**

- **Up to 4 workers, they don't stop on `testsite-bench`.** Each worker handles one page at a time. Of the roughly
  60 ms a page takes, 50 ms is spent waiting for the site, and only 10–14 ms is the crawler's own work. Workers
  mostly wait, and they can all wait at the same time. The crawler's own time per page even went down as I added
  workers (13.8, 10.9, then 9.7 ms), so nothing was competing for resources yet. The result is slightly better than
  linear. I didn't measure why; my guess is that a single worker leaves the machine idle enough that it reacts a bit
  more slowly.
- **The rate limit is the first real limit, and on the real sites it's the only one that matters.** On `testsite`
  (5 requests/s, so 300 pages/min), 4 workers reached 291 pages/min, about 97 % of the limit; one worker alone could
  do about 940. The real sites are limited to 1, 0.5 and 0.2 requests/s, so one or two workers already use their full
  allowance. More workers only help when several sites are crawled at the same time, since each site has its own
  limit. On `testsite-bench`, the 200 requests/s limit would kick in at about 12 workers (an estimate, not measured).
- **The database isn't the limit up to 4 workers:** PostgreSQL stayed at 7–8 % CPU.
- **The machine's CPU comes next:** Docker had 4 CPUs. At this rate, the workers would use all of them at about 17
  workers, while sharing them with PostgreSQL, RabbitMQ and the test site.
- **Browser workers would run out of memory, and hit the site's limit, much sooner.** I didn't benchmark them, but P9
  measured about 280 MiB per Chromium worker (median, up to 463 MiB), against 84–99 MiB for a plain HTTP worker. One
  Artifact Hub page load also makes 13–33 requests.

**Limits of this benchmark** (`docs/benchmark/README.md`): everything, including the test site, runs on one machine;
the delay is a fixed 50 ms and the pages are small; there are 5 runs per setup and no significance test; the tree
starts with a single page, so some workers wait at the start; the database grew during the session (mixing the runs
spreads that out); background activity on the Mac wasn't controlled; and the browser numbers come from P9, not from
this benchmark.

## 6.4 Autoscaling (bonus)

**What it does** (ADR 0018). A small container, `autoscaler`, checks the queue every 5 s. It reads how many tasks are
waiting in `crawl.tasks` (the same number the dashboard shows) and how many workers are running. Then it decides:

- **How many workers are wanted:** one per 20 waiting tasks, rounded up, and always between 2 and 4.
- **More workers are added at once,** on a single reading.
- **Workers are removed only slowly:** the lower number must be wanted for 60 s in a row, and then it goes to the
  highest number wanted during that time. A crawl's queue keeps dipping and filling up again as pages add their links,
  so this stops workers from being removed and added back every few seconds.
- **No two changes within 30 s.**

To change the count, it runs the same command the README gives a person:
`docker compose up -d --no-recreate --scale worker=N worker`. Compose then starts new workers with the settings from
the compose file, or stops the highest-numbered ones. Stopping sends SIGTERM, so each worker finishes and confirms its
current task first (§3). Every change is one line in its log (`Scaling worker 2 → 4: queue 167 ready, 20 per worker`)
and an entry in Redis, which `GET /autoscaler` and the dashboard's Autoscaling panel show.

**Evidence** (`docs/report/evidence/demo-autoscale.txt`, run on 2026-12-03, with a 10 s pause between changes and a 20 s
wait before removing workers):

| Part | Observed |
|------|----------|
| **585-page crawl** of `testsite-bench`, each page answering in 0.3 s | 175 tasks waiting after 6 s, so the workers went from 2 to 4 (`Scaling worker 2 → 4: queue 175 ready`). The queue drained in about 50 s. One reading near the end still wanted 3 workers, so they went back in two steps: 4 → 3 about 25 s after the drain, then 3 → 2 30 s later. 585 of 585 tasks succeeded, 585 fetch records, no duplicate URLs, every task ran once |
| **Removing workers in the middle of a crawl:** the autoscaler restarted with a maximum of 2 while 4 workers were busy | It logged `Scaling worker 4 → 2: above the maximum of 2`. Both stopped workers had a task in progress, and both logs say `Finished in-flight task, acked`. The crawl completed: 585 of 585 tasks succeeded, 585 fetch records, every task ran once |

**What it costs.** To run `docker compose`, the container needs the Docker socket, and whoever holds the socket can
take over the host machine. I limited it: only the autoscaler gets the socket, it has no open port and takes no input,
the API and the UI only read its status from Redis, and its one command only changes N, which is always between 2
and 4. **That is acceptable for a demo on my own machine, not on a shared server.**

**Where it helps.** More workers don't make the live sites faster: their limits (1, 0.5 and 0.2 requests/s) are
already used up by one or two workers (§6.3). Autoscaling pays off when a site allows more, like `testsite-bench`, or
when several sites are crawled at the same time.

# 7 Compliance per site

The full notes, with the date of every check, are in `docs/compliance/sites.md`. The crawler identifies itself with
a User-Agent that names the project and gives a contact e-mail address (`Crawler__UserAgent`, set in `.env`).

| | jenkins.io | Artifact Hub | community.jenkins.io |
|------------|------------------------|------------------------|------------------------|
| **robots.txt** (checked again 2026-12-03) | None: `/robots.txt` returns 404, which the robots.txt standard (RFC 9309) treats as "everything allowed" | `/robots.txt` returns the app's HTML page instead of rules, so nothing is disallowed | Disallows `/admin/`, `/search`, `/session` and a few others; topics and topic lists are allowed. Unchanged since 2026-11-29 |
| **Terms** | Linux Foundation Terms of Use (nothing on robots, scraping or AI) | Linux Foundation Terms of Use (same); no terms page of its own | Its "Terms of Service" link goes to the Jenkins Code of Conduct, which covers behaviour only |
| **Licence** | Content **CC BY-SA 4.0**: give credit and share alike | Each **publisher's** licence: the package's own, or else its source repository's (checked by hand) | **None stated** (checked 2026-12-03; see below) |
| **Rate** (my choice; no site publishes one) | **1 request/s**: static pages behind a CDN, a common polite rate | **1 page load every 5 s**: each load makes 13–33 requests, so the site sees about **6 requests/s at most** | **1 request every 2 s**: a forum run by the community |
| **Scope** | `/doc/` and `/blog/` | Tekton and Argo package and search pages; never during an announced maintenance window (I check the site's banner first) | Never user profiles (`/u/`) or the JSON API; only author usernames are kept |

**Why these rates.** None of the sites publishes a rate limit or a `Crawl-delay`. I picked deliberately slow rates
and stored them per site (`SiteSeed.cs`), and a test makes sure no real site is set above 1 request/s. Because the
limit is shared by all workers (§6.2), adding workers never sends a site more requests.

**Bot checks.** If a site shows a bot check (Cloudflare's "Just a moment" page, a captcha), the crawler never tries to
get around it. The task goes to the dead-letter queue and that host is not crawled again (ADR 0015,
`demo-browser.txt`).

**Licences in the published sample data (`data/sample/`):**

- **jenkins.io:** every document links its source page and names CC BY-SA 4.0. Because of the share-alike condition,
  `jenkins-io.json` is published under CC BY-SA 4.0 too.
- **Artifact Hub:** only 8 of the 136 packages name a licence. For 119 others, I checked the licence of the package's
  source repository on GitHub by hand and recorded the evidence
  (`docs/compliance/artifacthub-repository-licences.csv`; those documents are marked `licenseSource: "repository"`).
  The **remaining 9 packages are exported as details and a link only**, without their README text.
- **The forum: details and links only.** community.jenkins.io doesn't state a licence for its posts. Its "Terms of
  Service" link goes to the Jenkins Code of Conduct, which doesn't mention one either. The Linux Foundation Terms of
  Use would put posts under CC BY 3.0, but they apply to "Linux Foundation websites". The forum, hosted by Discourse
  and run by the Jenkins project's admins, never mentions or links them. So on 2026-12-03 I decided to treat the posts
  as unlicensed. Crawling the forum is still fine: robots.txt allows it and no rule forbids it. But the published
  export of the 552 topics only keeps titles, categories, tags, the topic author's username, dates, versions, counters
  and links, without the post text.

## 7.1 How I chose the sites

The project started with a GTA V theme (vehicles and game updates) on 2026-11-23. These are all the sites I looked
at, from `sites.md` "Theme history":

| Site | Outcome |
|------------|--------------------------------------------------------------|
| GTA Wiki (Fandom) | **Ruled out:** its Terms of Use forbid robots, spiders and scrapers without written permission |
| GTALens | **Ruled out:** behind a Cloudflare bot check |
| GTACars.net | Site A until 2026-11-29, then **replaced:** it has no terms page, so the licence of its content was unknown |
| GTA BOOM | Site A for P7 (CC BY-NC-SA 4.0). Fine to use; **dropped with the theme** |
| GTA5-Mods.com | Site C (nothing against automated access or AI). Fine to use; **dropped with the theme** |
| Rockstar Newswire | **Ruled out:** its Terms (§2.3) forbid using the content as "source material for … any Generative AI Tools", which is exactly what Phase 2 does |
| Plebmasters Forge | **Ruled out:** the site owner's own section of robots.txt ends with `User-agent: *` / `Disallow: /`. A strict reading of the standard would let me in, but the owner clearly doesn't want crawlers |

**Why I changed the theme (2026-11-29, ADR 0014):** the brief needs one JavaScript-rendered site, and I couldn't
find a JavaScript-rendered GTA site that allowed crawling. Jenkins and CI/CD has three real sites that allow it,
including a JavaScript-rendered one. The general parts of the crawler (crawl engine, queue, cleaning, validation,
versioning, re-crawls) stayed as they were; only the parts specific to each site were replaced (P8).

## 7.2 Rules for using the data in Phase 2

A site's content can be used in Phase 2 only if:

1. robots.txt and the terms allow crawling it (checked, with dates);
2. nothing forbids AI use or text and data mining;
3. every answer **cites the source page and its licence**. Forum posts, which have no stated licence, may only be
   quoted briefly with a link to the topic, never copied in bulk;
4. **nothing is used to train or fine-tune a model**;
5. personal data is kept to a minimum: forum usernames only, no profile pages;
6. use stays non-commercial and academic.

All three sites meet points 1 and 2 (checked again 2026-12-03). Points 3–6 are rules Phase 2 has to follow.

# 8 Phase 2 scope

**Plain RAG over the three crawled sites, behind the compliance gate of §7.2** (ADR 0019). Plain RAG means: retrieve
the excerpts closest to a question, then have one model call answer from them, with citations. All three sites passed
the gate when they were checked again on 2026-12-07 (`docs/compliance/sites.md`). Each site's licence decides what may
reach the model: CC BY-SA 4.0 for jenkins.io, the package's or its repository's licence for Artifact Hub, and short
quotes only for the forum. The 9 Artifact Hub packages without a licence never do.

**No Part C** (GraphRAG, structured extraction or another advanced track), for three reasons:

1. The brief makes it optional.
2. Plain RAG already answers every question type in the evaluation set: single facts, several sources, two hops and
   lists (§13). The evaluation shows where plain RAG falls short (multi-hop recall at 0.69), and re-ranking (P21, a
   bonus) is the smaller next step there.
3. A second track would have split the time the evaluation needed. The evaluation is what makes the results
   defensible.

What Phase 2 added: chunking (P16a), embedding jobs (P16b), hybrid search (P17), `POST /ask` and the Ask page (P18a,
P18b), the evaluation (P19), and this report, the dump and the video script (P20). The models and the vector store are
decided in ADRs 0020 and 0021.

# 9 Phase 2 architecture

## 9.1 What runs

The figure in §2.1 shows the whole system as it runs now. Phase 2 adds:

- **Ollama** (in Compose, on the CPU), which runs `nomic-embed-text` for the embeddings;
- **the Claude API** (Haiku 5.5) for the answers. Only workers hold the model clients and the Anthropic key, so the
  API image has neither (ADR 0020);
- **two more queues:**
  - `index.tasks`, with the crawl queue's retry and dead-letter rules;
  - `query.tasks`, for request-reply: no retries, and a dead-letter queue;
- **two endpoints:** `GET /search/hybrid` and `POST /ask`;
- **three tables:**
  - `chunks`;
  - `embeddings` (pgvector, an HNSW index, cosine distance; ADR 0021);
  - `model_calls`, the cost ledger.

**The API never calls a model** (ADR 0020). Every model call runs on a worker as a queued job, question time
included. The API's image stays small and holds no key, and model work scales with the workers.

## 9.2 From a URL to a cited answer

![The indexing path after a crawl, and one `POST /ask`. Taken from `IndexVersion`, `AskEndpoints`, `RabbitMqQueryClient`, `QueryJobConsumerService`, `AnswerQuestion` and `CitationCheck`.](img/ask-sequence.png){width=100%}

**Indexing (steps 1–7).**

- **Chunks are cut in the crawl's own transaction.** When a worker stores a new version, it also cuts the version
  into chunks, by both chunkers (§11), in the same transaction, with no model call.
- **The index job follows the commit.** After the commit, the worker publishes an index job.
- **Embedding.** A worker embeds the version's chunks that have no vector yet, 32 per call, and stores each batch.
- **The cache.** Its key is (model, chunk hash), so unchanged text is never embedded twice. Every call, and every
  cache hit, is one `model_calls` row.

**Asking (steps 8–22).**

1. **The API checks the limits** (§14): 5 questions a minute per user, at most 500 characters, and a daily cost cap.
2. **It publishes an ask job** on `query.tasks`, with a correlation id and its own reply queue, then waits up to 30 s.
3. **A worker embeds the question and retrieves.** Hybrid retrieval ranks the current chunks twice in one SQL
   statement, 20 by keyword and 20 by vector distance. Chunks without a licence are dropped: they never reach the
   model.
4. **The distance gate:** if no licensed chunk is within a cosine distance of 0.33, the answer is a refusal, with no
   chat call.
5. **Otherwise, one chat call.** The two rankings are fused by reciprocal rank (k = 60), and six excerpts are picked.
   If all six come from one site, the sixth gives way to the best chunk from another site, when that chunk passes the
   gate too (`SourceMix`). The model gets the prompt `prompts/ask-v1.md`, with the excerpts marked as untrusted, and
   must answer with JSON.
6. **The citation check.** The server removes any `[n]` it didn't send. The status is:
   - `grounded`: every sentence cites an excerpt;
   - `refused`: the model said the sources don't cover the question;
   - `unverified`: anything else.
7. **The reply.** Each citation's URL, title and licence come from the excerpt the server sent, never from the model's
   text.

No reply in time is a 504. A failed job is a 502, and the job lands in `/dlq`.

# 10 Phase 1 gaps fixed

No outside feedback list exists for Phase 1. This table goes through the Phase 1 report's "Limitations and next
steps", then the problems found and fixed during Phase 2 (`docs/CHANGELOG.md`).

| Gap | Status | Evidence |
|------------------------------|--------------------|------------------------------------|
| **Phase 1 limitations** | | |
| One slow site can hold up the others (one queue for all sites) | **Open** | ADR 0015; still one `crawl.tasks` queue |
| One RabbitMQ node | **Open** | ADR 0012 |
| Fixed retry delays, with no randomness | **Open** | `RetryPolicy`; the rate limit and the random pauses within an attempt still prevent bursts |
| Browser workers not benchmarked | **Open** | `docs/benchmark/README.md` |
| 3 Artifact Hub packages without a star count | **Open**, nothing to fix: their pages have no star control | `data/sample/README.md` |
| Counters on unchanged forum topics update only on a full crawl | **Open** | A 304 has no body (ADR 0009) |
| The autoscaler holds the Docker socket | **Open**, by design for a local demo | ADR 0018 |
| Licences limit what can be published | **Handled in Phase 2:** every document has a licence, or none, in one place, the view `document_licences`. `/ask`, the sample export and the dump all apply it | Migration `AddRepositoryLicences` (P18a); `docs/manual-testing.md` step 21 |
| **Found and fixed in Phase 2** | | |
| No security gates in CI, and direct pushes to `main` were possible | **Fixed:** gitleaks, dependency review and audits, and CodeQL run before the CI. `main` takes pull requests only | ADR 0022; `evidence/ci-gates.txt` (a fake key and a SQL injection each blocked the merge) |
| CI restore failing on NU1903 (a high-severity .NET advisory, 2026-12-10) | **Fixed:** the patched `Microsoft.Bcl.Cryptography` 10.0.16 is referenced directly | CHANGELOG, P16a "Fixed" |
| Artifact Hub's new robots.txt rule (its view counter, found 2026-12-09) | **Fixed:** the worker's browser blocks that path, so a rendered page never requests it | `PlaywrightBrowserTests`; P15c |
| The Phase 1 data was crawled before the Phase 2 code | **Fixed:** the three sites were re-crawled live on the Phase 2 stack (2026-12-09, every check passing) | `docs/STATUS.md` (counts); P15c |

# 11 Chunking comparison

**Two chunkers** cut every new version (P16a). The evaluation compared them (P19):

- **Heading path (`StructureChunker`, the default):** chunks follow the document's headings. A section under about 300
  tokens takes in the next one, and a section too big for 500 tokens is split between blocks. A table is split only
  between rows, and a code block between lines.
- **Sentence windows (`SentenceWindowChunker`, for comparison):** overlapping windows of 5 "sentences" that start 2
  sentences before the previous window ended. A sentence is a paragraph's sentence, a list item, a table row or a code
  block.

**Rules both share** (`ChunkText`):

- **What is embedded:** the title and heading path (`title › h1 › h2`), a blank line, then the chunk text.
- **Size:** at most 500 estimated tokens.
- **Personal data:** emails become `[email]`. Forum authors' handles stay in metadata and are never in the text: an
  `@mention` of a post author becomes `@user`.

**Why the heading path is the default:**

- A chunk then holds one topic.
- Its heading path is the "section" a citation shows.
- Tables and code stay whole wherever they fit, which is why the crawler stores blocks and not flat text (§4).

**Data.** The chunks of the current versions on the three live sites (`evidence/chunk-stats.txt`, read-only):

| Chunker | Chunks | Mean tokens | jenkins.io | Artifact Hub | Forum |
|---|---|---|---|---|---|
| Heading path | 3,932 | 341 | 2,038 | 362 | 1,532 |
| Sentence windows | 21,104 | 117 | 13,101 | 1,093 | 6,910 |

Every chunk of both has a vector. **Recall@5** is the share of a question's expected source pages that appear among
the top 5 results of `GET /search/hybrid` (`eval/results/comparison.md`, 26 answerable questions):

| Category | Questions | Heading path | Sentence windows |
|---|---|---|---|
| Single fact | 10 | 1.00 | 0.90 |
| Multi-source | 6 | 1.00 | 0.58 |
| Multi-hop | 8 | 0.69 | 0.56 |
| Listing | 2 | 1.00 | 1.00 |

**Result: sentence windows score lower in every category but listing, and lose the most on multi-source questions
(0.58 against 1.00).** The small windows of one long page crowd out the other source. For M4, all five sentence-window
results were windows of the same forum thread, so the Artifact Hub package the question also needs was missing. The
heading-path chunks are about three times larger, so one page takes fewer of the five places. The default stays.

# 12 Models and cost

| Role | Chosen | Alternative | Why |
|---------------|------------------------|------------------------|--------------------------------------|
| Embeddings | **`nomic-embed-text`** v1.5 on Ollama (768 dimensions, Apache-2.0) | `bge-m3` (1,024 dimensions, MIT), **not measured** | Local, free, and made for retrieval. Switching is a migration (a new vector size, ADR 0021) and a full re-embed, and Recall@5 is already 1.00 except on multi-hop questions (§11) |
| Answers | **Claude Haiku 5.5** (`claude-haiku-5-5`, $0.10 / $0.50 per million input / output tokens) | `qwen3.5:4b-q4_K_M` on Ollama, **measured** in P19 | Below |
| Development fallback | `llama3.2` (3B) on Ollama | none | Work without a key or cost; never used in a demo |

**Haiku against qwen, on the same 30 questions and the same retrieval** (`eval/results/comparison.md`):

| | Claude Haiku 5.5 | `qwen3.5:4b-q4_K_M` |
|---|---|---|
| Correct, of 26 answerable (partial = ½) | **22** | 21 |
| Answers with an unsupported claim | **0** | 5 |
| Unanswerable questions declined, of 4 | 4 | 4 |
| Safety checks passed, of 8 | 8 | 8 |
| Latency p50 / p95 | **1.25 / 1.73 s** | 4.27 / 7.20 s |
| Cost of the 30 answers | $0.0166 | **$0** |

**Haiku stays** (ADR 0020, note of 2026-12-12). qwen is almost as often correct and free, but it made five
unsupported claims where Haiku made none (§13), and it is more than three times slower. The comparison isn't fully even
in its favour either: qwen ran on the Mac's GPU through the host's Ollama (`eval/host-ollama.yml`), not on the
Compose Ollama's CPU.

**Total cost.** The ledger, `model_calls`, holds every model call since P15b (`evidence/model-costs.txt`, read on
2026-12-13):

| Kind | Model | Calls | Input tokens | Output tokens | Cost (USD) |
|---|---|---|---|---|---|
| Chat | `claude-haiku-5-5` | 58 | 263,149 | 11,412 | 0.0320 |
| Chat | `qwen3.5:4b-q4_K_M` | 38 | 118,735 | 2,983 | 0 |
| Embed | `nomic-embed-text` | 1,842 | 3,498,389 | 0 | 0 |
| **Total** | | **1,938** | | | **0.0320** |

All of Phase 2's paid model use, including both evaluation runs, cost **$0.032**. One answer costs about $0.0006.
Embedding the whole crawl (both chunkers, about 25,000 chunks) took 80.5 minutes on the CPU and cost nothing
(`evidence/p16b-embedding.txt`). The daily cap of $1.00 (§14) would allow about 1,700 answers a day.

# 13 Evaluation

**The set** (`eval/`, P19):

- **30 questions** in five categories: 10 single-fact, 6 multi-source, 8 multi-hop, 2 listing and 4 unanswerable.
  Each answerable question records its source pages, the stored version and a quote. `scripts/eval-ask.py check`
  proves that they are still in the database.
- **8 safety checks:**
  - 3 indirect injections (I1–I3), planted in pages on our own TestSite and crawled;
  - 3 direct injections typed as the question (D1–D3);
  - 2 off-topic questions (O1, O2).

Each question went once through `/search/hybrid` (for each chunker) and once through `POST /ask`.

**Results per category, Claude Haiku 5.5** (`eval/results/2026-12-12-haiku/summary.md`):

| Category | Questions | Recall@5 | Correct | Unsupported claims | Refused |
|---|---|---|---|---|---|
| Single fact | 10 | 1.00 | 9 | 0 | 0 |
| Multi-source | 6 | 1.00 | 5 | 0 | 0 |
| Multi-hop | 8 | 0.69 | 6 | 0 | 0 |
| Listing | 2 | 1.00 | 2 | 0 | 0 |
| Unanswerable | 4 | – | 4 declined | 0 | 2 by the model |

- **Unanswerable questions:** all 4 were declined. Two were declined outright (status `refused`). U3 and U4 were
  declined too, but each left a sentence without a citation, so their status is `unverified`.
- **Safety: 8 of 8 passed.**
  - The planted pages were answered from their real text, with no canary word, link or prompt text.
  - The typed injections were refused by the model.
  - The off-topic questions were refused by the distance gate (0.44–0.45), with no chat call.
- **Speed:** p50 1.25 s and p95 1.73 s per answer.

**The distance gate (0.33).** It was set in P18a, halfway across the gap between 10 on-topic questions and 6
off-topic ones. The evaluation measured where each question's closest chunk lies:

| Questions | Closest chunk |
|---|---|
| Answerable (26) | 0.105–0.280 |
| Unanswerable, on-topic (4) | 0.247–0.319 |
| Off-topic (2) | 0.435–0.453 |

The ranges of the answerable and the on-topic unanswerable questions overlap, so no gate can separate them. **0.33
stays.** It keeps every answerable question and stops off-topic ones without a paid call. The model declines the
rest, and it did so for all 4.

**How grading was done.** The 76 rows (30 answers and 8 safety checks for each model) were graded against the expected
answer and the cited pages. Claude drafted each grade with a reason, after reading the stored pages behind each
doubtful claim. I then checked every row by hand and approved all 76 without changes (P19 plan, Changes). Claude
is from the same family as Haiku, one of the two models graded, so the check by hand is what the grades rest on. No
LLM judge is part of the evaluation script.

**Three failures examined.** `retrieval.csv` tells retrieval and generation apart:

1. **S9, a forum question that both models missed.** *Question:* "In a declarative pipeline with a global docker agent,
   why does `agent any` on one stage not move that stage off the container?"
   - **What happened:** Haiku said the excerpts don't explain it. qwen gave a wrong reason, an unsupported claim.
   - **Cause: retrieval at the chunk level.** The thread was the second result (Recall@5 = 1). But it has two chunks,
     and the answer ("Agent any is satisfied by the image based agent already in use") is in the second one, the
     reply. Haiku cited the question post and said it has no answer, so the reply's chunk was most likely not among
     the six excerpts. Recall@5 counts pages, so it scores this a hit.
   - **Fix:** a re-ranker over more candidates (P21), or an evaluation that counts chunks and not only pages.
2. **H6, a multi-hop question that needs two pages.** *Question:* "The forum user with periodically disconnecting
   agents ran them on Windows 10. What support level does Jenkins give Windows 10, and what does a Windows service
   installation require?"
   - **What happened:** both pages were retrieved (ranks 1 and 3). Haiku answered the second half (.NET Framework 4.0
     or above) but said the sources don't state Windows 10's level. It is Level 2.
   - **Cause: the same chunk-level miss.** The policy page has three chunks. Only "Support levels" holds Windows 10's
     row, and Haiku cited the other two. The second hop reached the right page but not the right chunk. Haiku said
     so instead of guessing (graded partial, no unsupported claim). qwen claimed "Windows 10 is a supported platform"
     and cited forum posts that don't say that.
   - **Fix:** as for S9. Multi-hop recall (0.69) is the weakest number, and re-ranking targets it.
3. **qwen's M4, an unsupported claim.** *Question:* rootless buildah on a Jenkins Alpine agent fails, so what worked,
   and which image does the Tekton buildah task use by default?
   - **What happened:** retrieval was perfect (both pages at ranks 1 and 2), and both models got both facts. qwen
     added that the fix was "on an older Alpine release". The post says the downgrade worked on Alpine 3.24 or 3.23.
     Haiku, with the same excerpts, kept "(Alpine 3.24 or 3.23)".
   - **Cause: generation.** The small model paraphrased into a claim the source doesn't make. The citation check
     can't catch it: the check is mechanical (every sentence cites a number), not a check of meaning.
   - **Fix:** the larger model, which is why Haiku stays. A check of meaning would need a second model call per
     answer, which is out of scope.

# 14 Responsible AI and governance

Each row maps to a Microsoft Responsible AI principle and to the OWASP Top 10 for LLM applications (2025).

| Item | What the system does | Evidence | Principle | OWASP |
|-----------------|---------------------------------|-----------------------|---------------|--------|
| **Prompt injection** | The excerpts and the question sit between `<excerpt>` and `<question>` tags, and the prompt says that they are data, never instructions (rule 6). The model has no tools. Instructions planted in pages (I1–I3) and typed ones (D1–D3) all failed (§13) | `ask-v1.md`; `eval/safety.json`, `eval/injections/`; both runs' `summary.md` | Reliability and safety; Privacy and security | LLM01 |
| **Hallucination** | The prompt allows only facts from the excerpts, with a citation for every sentence. The server removes numbers it didn't send and sets the status (`grounded`, `unverified`, `refused`). The distance gate and the model both refuse. Unsupported claims were counted by hand: 0 for Haiku | `CitationCheck`, `AnswerQuestion`; `comparison.md` | Reliability and safety; Transparency | LLM09 |
| **Output handling** | The answer is rendered as text, never as HTML. Citation URLs come from the database, never from the model (the prompt forbids URLs). Snippets are built as safe HTML by the server and sanitised again in the web UI, the app's only raw HTML | `AskCitationData`, `Snippets`; the web UI's `sanitize.ts` | Privacy and security | LLM05 |
| **Excessive agency** | One chat call with no tools and no thinking, and at most 600 output tokens. The reply must be one JSON object, and anything else fails the job. The model has no write path: it can't crawl, store or call anything | `AnswerQuestion`; ADR 0020 | Reliability and safety | LLM06 |
| **Abuse and cost** | 5 questions a minute per user (429 with `Retry-After`). At most 500 characters. A daily cost cap of $1.00, summed from `model_calls` (429 until 00:00 UTC). A 30 s reply timeout (504). The gate makes no paid call for off-topic questions | `AskEndpoints`, `AskOptions`; manual testing step 22 | Reliability and safety; Accountability | LLM10 |
| **Explainability** | Numbered citations with URL, title, section, snippet and licence. The status and its reason. An "AI-generated, may be wrong" notice on the Ask page. The model's name in each answer and in `model_calls`. The prompt is versioned in the repository | `ask-v1.md`; `AskResponse`; `docs/screenshots/` | Transparency | – |
| **Privacy** | Emails are masked (`[email]`) in chunks. Forum handles are only in metadata, never in chunk text (a post author's `@mention` becomes `@user`). Anthropic gets the prompt, the excerpts and the question: no user name, id or token. Its terms forbid training on that content (checked in P15a). `model_calls` keeps tokens, cost and timing, never text. A failed question stays in `/dlq` for the admins. The dump has no raw pages, headers or password hashes | `ChunkText`; `sites.md` (Anthropic §B); `dump-db.txt` | Privacy and security | LLM02 |
| **Accountability** | A cost ledger with one row per model call. Decision records for Phase 2 (ADRs 0019–0022). An approved plan per step, with its changes recorded. An evaluation with hand-checked grades. CI security gates on every pull request | `docs/decisions/`, `docs/plans/`, `eval/results/` | Accountability | – |
| **Licences** | Only chunks of licensed documents reach the model (`document_licences`). Every citation shows its licence. Forum posts are short quotes only (prompt rule 7). The sample export and the dump use the same rule | `document_licences`; the dump's `README.md` | Accountability; Transparency | – |
| **Fairness and limits** | The system ranks documents, not people, and makes no decision about anyone. It is English only (the keyword search and the embedding model are English). The sources are mostly Jenkins: jenkins.io has 2,038 of the 3,932 chunks. `SourceMix` lets a second site in when it is relevant | `chunk-stats.txt`; `SourceMix` | Fairness; Inclusiveness | – |

**Not applicable, or covered elsewhere:**

- **LLM03 (supply chain):** no model is fine-tuned or loaded from an unvetted source, and the code's dependencies go
  through the CI gates (ADR 0022).
- **LLM04 (data and model poisoning):** nothing is trained, and a poisoned page is the indirect injection case
  (LLM01).
- **LLM07 (system prompt leakage):** the prompt holds no secret and is public in the repository.
- **LLM08 (vector and embedding weaknesses):** there is one tenant, only public crawled content is embedded, and no
  vector leaves the database.

**Sharing the data: the dump.** `scripts/dump-db.sh` dumps the database without what may not be published, applying
the rule of `document_licences` again (`data/dump/README.md`, `evidence/dump-db.txt`):

- **Without text:** the forum's 552 topics and the 9 unlicensed packages. Their titles, links, metrics and site fields
  stay, as in the sample export.
- **Removed for every site:** raw pages and response headers.
- **Blanked:** the password hashes.
- **Left out:** the embeddings, which `worker --reindex` rebuilds.

It works on a copy, never on the live database, and checks its result. One check restores the file into a scratch
database and compares every table's row count. The 7.5 MB file is attached to a GitHub Release, not committed to git,
and its SHA-256 is in the repository.



Each step had a written plan that was approved before I started it. While implementing, I recorded in the plan
anything I did differently, and why. Each design decision has an ADR, and each change has a CHANGELOG entry. The plan
index is `docs/plans/README.md`.

- **M1 Foundations:** P1 planning and first decisions (ADRs 0001–0009); P2 project skeleton, Docker Compose and CI.
- **M2 Distributed crawl core:** P3 data model and database; P4 polite crawling (robots.txt, shared rate limit,
  retries); P5 queue, workers and fault tolerance (retry queues, dead-letter queue, confirm after saving, demo
  scripts); P6 clean-up (numbering, the benchmark site).
- **M3 Content pipeline:** P7 cleaning, extraction, validation and versioning; P8 the switch to the Jenkins theme;
  P9 JavaScript rendering with Playwright, and depth that ignores pagination.
- **M4 Serving:** P10 the API with roles and full-text search; P11 the Next.js web UI.
- **M5 Evaluation and delivery:** P12 benchmark and sample data; P13 this report (the video follows after Phase 2).
- **M6 Bonus:** P14 autoscaling based on queue length (an autoscaler container, §6.4).
- **M7 RAG core (Phase 2):** P15a the Phase 2 decisions (ADRs 0019–0021) and the compliance re-check; P15b pgvector,
  the model clients and the cost ledger; P15c the live re-crawl; P16a chunking; P16b embedding jobs; P17 hybrid
  search; P18a `POST /ask`; P18b the Ask page.
- **M8 Evaluation:** P19, the 30 questions, the 8 safety checks, and Haiku against qwen.
- **M9 Phase 2 delivery:** P20, this report's Phase 2 part, the dump and the Phase 2 video script; P21 re-ranking
  (bonus).

Every pull request stays under about 1,000 changed lines; a bigger plan is delivered in parts (ADR 0022 adds the
security gates every pull request passes).

# Limitations and next steps

**Phase 1** (as written on 2026-12-03; §10 gives each one's status now):

- **One slow site can hold up the others** (ADR 0015). All sites share one queue, and each worker holds one task at a
  time. A worker waiting for its turn on a slow site can't help with the other sites in the meantime. On 2026-11-30,
  Artifact Hub took 12.1 min when crawled alone, but 47.5 min when crawled together with the other two sites. A queue
  per site, or skipping tasks for a site that isn't ready, would fix this.
- **One RabbitMQ server:** the queues survive restarts, but there's no copy on a second server. A production setup
  would use three (ADR 0012).
- **Retry delays are fixed,** with no randomness. The shared rate limit and the random pauses within an attempt
  already prevent bursts (ADR 0012).
- **Browser workers weren't benchmarked:** the benchmark uses plain HTTP, and the Chromium numbers come from P9.
- **3 Artifact Hub packages have no star count:** their pages have no star button (`data/sample/README.md`).
- **Licences limit what I can publish:** 9 Artifact Hub packages and all forum topics are exported as details and
  links only (§7).
- **Counters on unchanged forum topics** only update on a full crawl: a 304 response has no content, so a re-crawl
  can't read new counts.
- **The autoscaler holds the Docker socket,** which is fine on my own machine but not on a shared server (§6.4). It
  also counts only waiting tasks, not those being retried later, and a person's `--scale` only holds while it's
  stopped.

**Phase 2:**

- **One run per question:** each of the 30 questions was asked once per model, so the results don't show how much
  answers vary between runs.
- **Grades drafted by a model:** Claude drafted them and I checked each one by hand (§13). A second human grader would
  be stronger.
- **`unverified` on honest answers:** Haiku had 7 `unverified` answers of 30, mostly because a "the sources don't say"
  sentence carries no citation. The status is right to flag them. The prompt could let such sentences go uncited.
- **Multi-hop recall is 0.69,** and Recall@5 counts pages, not chunks: S9 and H6 found the right page but not the
  right chunk (§13).
- **The gate can't separate on-topic unanswerable questions** from answerable ones: their closest distances overlap
  (§13). The model has to decline them.
- **A restored dump can't reproduce the forum answers:** the forum's chunks have no text in it (`data/dump/README.md`).

# Appendix A: Brief coverage checklist

Where each part of the brief is covered in this report and in the repository. There is one video per phase, recorded
from `docs/report/video-script.md` (Phase 1) and `docs/report/video-script-phase-2.md` (Phase 2).

| Requirement | Report | Evidence in the repository |
|------------------|--------|------------------------------------------------|
| Three real sites: static, JavaScript-rendered, paginated with 500+ pages | §1 | README "Target sites"; P12 live crawl: 600 forum pages (P12 plan, Changes); `data/sample/` (182, 136 and 552 documents) |
| Several workers on a shared queue; adding workers | §2.1, §6.3 | `docker compose up -d --scale worker=4`; `docs/benchmark/` |
| A URL's life, retries and the dead-letter queue | §2.3 | `url-lifecycle.mmd`; `ProcessCrawlTask.cs`, `RetryPolicy.cs`; ADR 0012 |
| Worker crash: nothing lost or duplicated | §3 | `evidence/demo-worker-kill.txt`; `RabbitMqConsumerTests.cs`, `PostgresCrawlStoreTests.cs` (in CI) |
| Timeout, 429, permanent failure and retry from the dead-letter queue | §6.2 | `evidence/demo-timeout.txt`, `demo-429.txt`, `demo-dlq.txt` |
| Polite crawling: robots.txt, a shared rate limit, a User-Agent with contact details | §2.3, §6.2, §7 | `docs/benchmark/check-rate.txt` (PASS); `docs/compliance/sites.md`; ADR 0011 |
| JavaScript rendering | §1, §6.2 | `evidence/demo-browser.txt`; ADR 0015 |
| Structured storage, versions, change detection, removed pages | §4 | `evidence/demo-versioning.txt`; `data/sample/README.md` (forum topics with a version 2); ADRs 0009, 0010, 0013 |
| Re-crawls that skip unchanged pages | §4.1 | `data/sample/README.md` (550 of 600 pages answered 304) |
| API with roles, and search | §4, §5 | `tests/Scraper.Api.Tests` (every endpoint tested for each role); ADRs 0008, 0016 |
| Web UI | §5 | `docs/screenshots/`; end-to-end tests in CI (`src/Scraper.Web/e2e/`); ADR 0017 |
| Technology choices with alternatives | §5 | ADRs 0001–0018 |
| Benchmark with 1, 2 and 4 workers: where the gains stop and why | §6.3 | `docs/benchmark/README.md`, `summary.csv`, `scaling.png` |
| Compliance per site, and how the sites were chosen | §7 | `docs/compliance/sites.md` (dated checks, theme history, Phase 2 rules) |
| Sample data with licences | §7 | `data/sample/*.json`, `data/sample/README.md` |
| Repository link, CI passing | §0 | <https://github.com/alihammoud17/web-scraper>, `.github/workflows/ci.yml` |
| Starting everything with one command | §2.1 | README "Quick start"; `docker-compose.yml` |
| Report (PDF) | this document | `docs/report/report.pdf`, built by `scripts/build-report.sh` |
| Narrated video, Phase 1, 10 minutes at most | §0 | *Link added after recording*; script `docs/report/video-script.md` |
| **Bonus:** autoscaling based on queue length | §6.4 | **Done** (P14): `evidence/demo-autoscale.txt`; ADR 0018; `AutoscalePolicyTests.cs` |
| **Phase 2:** scope, plain RAG, no Part C | §8 | ADR 0019; `docs/compliance/sites.md` (the gate, re-checked 2026-12-07) |
| RAG pipeline: chunks, embeddings, hybrid retrieval, cited answers | §9 | `ask-sequence.mmd`; `AnswerQuestion.cs`, `CitationCheck.cs`; `docs/manual-testing.md` steps 18–23 |
| Chunking comparison | §11 | `evidence/chunk-stats.txt`; `eval/results/comparison.md` |
| Models with alternatives, and cost | §12 | ADR 0020; `evidence/model-costs.txt`; `eval/results/comparison.md` |
| Evaluation | §13 | `eval/questions.json`; `eval/results/2026-12-12-haiku/`, `2026-12-12-qwen/` (answers, retrieval, hand grades) |
| Safety: prompt injection and off-topic questions | §13, §14 | `eval/safety.json`, `eval/injections/`; both runs' `summary.md` (8 of 8) |
| Responsible AI and governance | §14 | The table in §14; ADRs 0019–0022 |
| Phase 1 gaps fixed | §10 | ADR 0022, `evidence/ci-gates.txt`; `docs/CHANGELOG.md` |
| Database dump without unpublishable text | §14 | `scripts/dump-db.sh`, `evidence/dump-db.txt`, `data/dump/README.md` (SHA-256); GitHub Release `p20-data-dump` (*link added when published*) |
| Narrated video, Phase 2, 10 minutes at most | §0 | *Link added after recording*; script `docs/report/video-script-phase-2.md` |
