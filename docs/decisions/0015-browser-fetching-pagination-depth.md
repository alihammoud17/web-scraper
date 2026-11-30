# ADR 0015: Browser fetching and pagination-aware depth

**Status:** Accepted (2026-11-30, P9; implements ADR 0005 and refines ADR 0011)

## Context
The brief needs one JavaScript-rendered site and one paginated site with 500+ pages.
- **Artifact Hub** (Site B) is a single-page app: its HTTP response is an empty shell. The rendered page loads 13–33
  requests per navigation (P9 step 1). ADR 0005 chose Playwright for the worker but left the details open: rate
  limiting, waiting, redirects, failures and bot challenges.
- **The Jenkins forum** (Site C) lists 30 topics per listing page (`/latest?page=N`, category listings `/c/…`). Depth
  counted every hop, so with `maxDepth 1` a crawl reached one listing and its topics (76 pages in P8's run), far from 500.

## Decision
**Browser fetching** (`Scraper.Infrastructure.Browser`, worker only):
- **Routing:** an `IBrowserFetcher` port next to `IFetcher`; `PoliteFetcher` picks one by the site's `FetchMode`, after
  the same scope and robots.txt checks. robots.txt itself always goes over plain HTTP.
- **One headless Chromium and one browser context per worker**, started on the first browser fetch (HTTP-only workers
  never start it) and restarted if it disconnects; one new page per navigation. Images, fonts and media are aborted;
  `--disable-dev-shm-usage` because Docker's `/dev/shm` is 64 MB.
- **One rate-limit token per navigation**, from the same shared Redis bucket as HTTP. The page's own sub-requests aren't
  counted; the site's low rate (0.2 req/s) is set with them in mind.
- **Wait for a per-site `RenderReadySelector`** after `DOMContentLoaded`, within one deadline (`Crawler__AttemptTimeoutSeconds`).
  Never network idle. For Artifact Hub: a package's star count (the last API call; it also exists when a package has
  no README), the app's not-found view, or search cards (related-package links, README links and `#` anchors excluded:
  each of them matched before the content was complete during P9's checks).
- **Redirects** (by the server, or by the page's own script) are reported with the final URL and no body, so the target
  goes through scope, robots.txt and the rate limit like any URL (ADR 0011's rule, kept).
- **Failures** map onto types `FailureClassifier` already knows: timeouts → `TimeoutException`, browser and network errors
  → `HttpRequestException` (transient); error statuses are returned as statuses, so 429/503 are retried as for HTTP.
- **Bot challenges** (a challenge title, a `cf-mitigated: challenge` header, a challenge form or captcha frame) throw
  `BotChallengeException`: permanent, dead-lettered, and the worker sends no further navigation to that host. The
  crawler never tries to solve, wait out or get around one; the operator stops and picks a fallback site
  (`docs/compliance/sites.md`).
- **No conditional requests** for rendered pages: change detection is the content hash (ADR 0009).

**Pagination-aware depth:** `SiteConfig.PaginationPathPatterns` (robots syntax) names a site's listing pages, and
`SiteConfig.ChildDepth` decides each link's depth: **listing → listing keeps the depth**, every other link is one level
deeper, including a listing linked from a topic (topics can't restart pagination). The page budget bounds the paging.
The forum: `/latest` and `/c/` are listings, `maxDepth 1`, 600 pages. Artifact Hub's search pagination is buttons, not
links, so its search pages 1–7 are seeded instead.

## Rejected alternatives
| Decision | Rejected alternative |
|---|---|
| A separate `IBrowserFetcher`, chosen in `PoliteFetcher` | A composite `IFetcher` that looks the site up again: it hides the choice, and robots.txt (fetched through `IFetcher`) would go through the browser |
| One Chromium and context per worker, one page per navigation | A browser per navigation: 1–2 s start-up each time and no shared cache. One reused page: app state and memory leak between packages |
| One token per navigation | A token per sub-request: a page would wait seconds for its own scripts, and Chromium's internal requests can't be cleanly paused |
| Wait for a selector | Network idle: slow, and never reached on pages with analytics or polling |
| Report redirects | Use the redirected page's content: an unchecked URL's content would be stored under the requested URL |
| Map onto existing exception types plus `BotChallengeException` (in Application) | `FailureClassifier` referencing Playwright: Infrastructure would depend on the browser library |
| `PaginationPathPatterns` + a pure `ChildDepth` rule | Hard-coding `?page=` for the forum; or `maxDepth 20`, which would also follow topic → topic links twenty levels deep |
| Artifact Hub search pages seeded | Following its pagination: there are no links to follow, and each extra navigation costs the site 13–33 requests |
| `--disable-dev-shm-usage` | Compose `ipc: host`: shares the host's IPC namespace |

## Consequences
- Artifact Hub costs the site about 6 requests per second at peak (0.2 navigations/s × up to 33 requests), stated in the
  report; the crawl is small (147 navigations) and never runs during an announced maintenance window.
- Only the worker image carries Chromium; the API image doesn't reference Playwright (architecture test).
- The worker image's Playwright tag must equal the package version (a repository test checks it), and its bundled Node.js
  driver must be executable for `pwuser` (fixed in the Dockerfile after the first compose crawl failed).
- A forum crawl from `/latest` pages until its budget: the quick content demo cancels its forum job once it has a sample.
- Incremental crawls re-queue known pages at `MaxDepth`: a known listing expands only into further listings, never into
  new topics; new topics come from the seeds.
- **Measured (2026-11-30):** with 4 workers, the three sites gave Artifact Hub 136, the forum 551 (600 pages) and
  jenkins.io 219 documents. Artifact Hub alone took 12.1 min (the estimate: 147 ÷ 0.2 req/s), but 47.5 min when sharing
  the queue with the other two sites. With one queue and prefetch 1, a worker holding a slow site's task waits for that
  site's token while other sites' tasks queue behind it (head-of-line blocking, as ADR 0011 anticipated). Spreading work
  across sites is left to the frontier/benchmark work; crawl time wasn't a P9 criterion.
- Workers use about 280 MiB (median) and up to 460 MiB with Chromium running; the worker image is 1.5 GB compressed
  (the Playwright base image ships three browsers), the API image 116 MB.
