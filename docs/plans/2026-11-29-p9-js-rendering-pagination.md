# P9: JS rendering (Playwright) for Artifact Hub & pagination-aware crawling

- **Date:** 2026-11-29
- **Milestone:** M3 Content pipeline
- **Branch:** `p9-js-rendering` (from `main` at `d56eb0f`)
- **Goal:**
  - Crawl **Artifact Hub** through a real headless browser. Only sites whose `FetchMode` is `Browser` are rendered.
  - Crawl **500+ pages** of the Jenkins forum, politely, with depth that understands pagination.
  - Reach **100+ valid documents per site**.
- **Status:** done (PR #7)
- **Approval:** approved in plan mode (2026-11-29)

## Context
The brief asks for one JS-rendered site and one paginated site with 500+ pages. P8 seeded Artifact Hub as `Browser` but
added no browser fetcher, and `POST /crawls` still answers 400 for it. With `maxDepth 1` from the single `/latest` seed,
the forum reaches only one listing and its topics (76 pages in P8's live demo), so 500+ pages is out of reach. P9
adds the Playwright fetcher (ADR 0005), the Artifact Hub extractor, and a generic "listing pages don't add depth" rule
in `SiteConfig`.

## Drift check (2026-11-29)
| # | Finding (docs vs code) | Effect on P9 |
|---|---|---|
| 1 | `Scraper.Infrastructure.Browser` is **empty**: it references only Application and `Microsoft.Playwright` 1.65.1. The Worker already references it, but nothing is registered | All browser code goes here; the Worker registers it. `ArchitectureTests` already keeps it out of the Api |
| 2 | `StartCrawl.cs:40-42` returns `Unsupported` for `Browser` sites ("arrives in P9"), and the Api maps that to 400 | Removed in step 4; the `StartCrawlTests` case is updated |
| 3 | `IFetcher` is HTTP-only, and **`RedisRobotsPolicy` fetches robots.txt through `IFetcher`** | A separate `IBrowserFetcher` port; `PoliteFetcher` picks one by `site.FetchMode`. robots.txt always goes over plain HTTP |
| 4 | ADR 0011: "every attempt takes a token" applies to the HTTP handler chain, and redirects are never followed automatically. A browser navigation fires 14–32 sub-requests (P8 probe) and Chromium follows redirects itself | ADR 0015 records the refinement: **one token per navigation**, sub-requests not counted (hence 0.2 req/s); a redirect detected after navigation is reported as `Redirected`, so its target is checked like any other URL |
| 5 | ADR 0005's body still names Rockstar Newswire (P8 only added a dated note) and has no rules for timeouts, redirects or challenges | ADR 0015 holds the implementation decisions; ADR 0005 gets a dated pointer to it |
| 6 | Artifact Hub seed: prefix `/packages`, **one** search page, depth 1, budget 200. The P8 probe showed that package pages link to **related Helm charts** (`/packages/helm/…`), which `/packages` puts in scope | Prefixes narrowed to the three kinds plus `/packages/search`; seeds are search pages 1–7 (step 5) |
| 7 | Forum seed: depth 1, budget 500, one seed (`/latest`). Depth counts every hop, so listing page 2 is already depth 1 and its topics depth 2 | `SiteConfig.PaginationPathPatterns` plus a pure `ChildDepth` rule (step 2); budget 600 |
| 8 | **jenkins-io gives 57 documents per 150 pages** (P8 live demo: 92 of the requests were 301s, because the site's links omit the trailing slash) | It misses "100+ valid documents per site", so its budget goes to 300 (step 2) |
| 9 | `sites.md`: Artifact Hub terms are "TODO: verify"; maintenance on **30 Nov 2026, 07:00–11:00 UTC** | Step 1 confirms the terms and avoids that window for every live run |
| 10 | Discourse listings link the same page in two forms (`/latest?page=2` and `/latest?no_definitions=true&page=2`) | They are two URLs to the seen set (a few wasted requests). Measured in step 6; no normalization special case unless the waste is significant |
| 11 | CI runs no browser, and there's no test gate for one | New `[BrowserFact]` gate (`SCRAPER_TEST_BROWSER=1`); CI installs Chromium for the new browser test project |
| 12 | The `MaxResponseBytes` limit (10 MB) exists only on the HTTP path | The browser fetcher applies the same limit to the rendered HTML |
| 13 | `page_fetches` already records the site's `FetchMode` (`ProcessCrawlTask` passes it in) | Browser fetches show up as `Browser` with no schema change |
| 14 | `ArtifactHubPackageFields`, `DocumentKind.Package`, `MetricsSnapshot.Stars`, the converter discriminator and the validator rules (kind, repository, version) **already exist** (P8) | The extractor only fills them in |
| 15 | The `save-plan` skill isn't available in this session (same as P6–P8) | After approval, the plan is written to `docs/plans/` directly, as before |

## Steps (one commit each; each updates `docs/CHANGELOG.md`)
- [x] 1. `docs(compliance): record the Artifact Hub rendered check and terms` (with this plan file)
- [x] 2. `feat(crawl): add pagination-aware depth for listing pages`
- [x] 3. `feat(browser): add the Playwright fetcher for browser sites`
- [x] 4. `feat(api): enable browser sites in POST /crawls`
- [x] 5. `feat(infrastructure): add Artifact Hub extractor with rendered fixtures`
- [x] 6. `feat(scripts): add the browser demo and the live 500+ page crawl`
- [x] 7. `docs: add ADR 0015 and update docs for P9`

### 1. Compliance check for Artifact Hub (outside the maintenance window)
- **One rendered headless load per page type, with our User-Agent and images, fonts and media blocked.** Run in a
  throwaway console in `mcr.microsoft.com/playwright/dotnet:v1.65.1-noble`, never committed, as in P4 and P8. Pages:
  - search page 1 of the seed query;
  - one Tekton task, one Tekton pipeline and one Argo template package page;
  - a non-existent package (to see the app's "not found" view).
- **Record:**
  - whether a challenge appeared (stop if so, see the challenge rule);
  - status and sub-request count per navigation;
  - the content selector each page type shows when it's ready;
  - every `/packages/search` anchor on a search page: are pagination and filters links, and with which parameters? This
    decides the exclusion patterns in step 5;
  - where name, version, publisher, repository, licence, stars and the README sit in the rendered DOM.
- **robots.txt:** re-check that it still answers 200 `text/html` (the app shell, so no rules). The existing
  `artifacthub-html.txt` fixture test covers it.
- **Terms:**
  - look for terms in Artifact Hub's own docs (`/docs`, the repository's README and `CODE_OF_CONDUCT`/`LICENSE`), and confirm that the **LF Terms of Use** apply through the footer's Linux Foundation links;
  - record the result in `sites.md`. Anything unconfirmed stays `TODO: verify`, but a missing terms page isn't a blocker.
- **Maintenance windows:** record the announced window, and add the rule "never run a live Artifact Hub crawl or check
  during an announced window; look at the site banner first" to `sites.md`.
- **Stop condition:** if a challenge appears, or a clause forbids crawling or AI use, stop and report before step 2.

### 2. Pagination-aware depth (Domain + Application, generic)
- **`SiteConfig.PaginationPathPatterns`** (`IReadOnlyList<string>`, robots syntax like `ExcludedPathPatterns`, matched on
  path and query with `RobotsPattern`): the site's listing pages. Each pattern must start with `/`. Column
  `sites.pagination_path_patterns text[] NOT NULL DEFAULT '{}'`.
- **`SiteConfig.IsListingPage(url)`** and **`SiteConfig.ChildDepth(parent, parentDepth, child) → int?`**: pure,
  unit-tested Domain logic. The rule:
  - listing page → listing page: **same depth** (pagination and category listings don't count as a level);
  - anything else: `parentDepth + 1`;
  - `null` when the result is over `MaxDepth`;
  - a listing found on a non-listing page (e.g. a topic linking back to `/latest`) is a normal `+1` hop. Topics can't restart pagination.
- **`ProcessCrawlTask.ChooseChildrenAsync`** uses `ChildDepth` per link. Redirect targets keep the parent's depth, as
  now. Unchanged: scope check → seen set → **page budget**. The budget is what bounds unbounded pagination.
- **Incremental crawls:** known pages are still re-queued at `MaxDepth`. A known listing therefore expands only to
  further listings, never to new topics; new topics are found from the seeds at depth 0, as today.
- **Seeds (migration `AddPaginationPatterns`):**
  - **jenkins-community:** `PaginationPathPatterns = ["/latest", "/c/"]`, `maxDepth 1` (listings at level 0, topics at
    level 1), **`maxPages 600`**.
    - Why 600: each listing has 30 topics plus a next link and about 8 category links, so 600 pages are roughly 20–25 listings and 575 topics, minus topics that appear in more than one listing.
    - The 100-page margin over the 500-page target absorbs redirects and duplicate listing forms (drift #10).
    - At 0.5 req/s: **600 ÷ 0.5 = 20 min**.
  - **jenkins-io:** `maxPages 150 → 300`. P8 measured 38% of fetches becoming documents (57 of 150), so 300 should give
    about 115. **300 ÷ 1 = 5 min.** No pagination patterns (the docs aren't paginated).
- **Tests (Domain, unit):**
  - listing → next listing keeps the depth;
  - listing → topic is +1;
  - topic → listing is +1, so dropped at `maxDepth 1`;
  - over `MaxDepth` → `null`;
  - the `/latest?no_definitions=true&page=2` form matches `/latest`;
  - no patterns = the old behaviour (every hop is +1);
  - patterns must start with `/`.
- **Tests (Application, `ProcessCrawlTask` with the existing fakes):** a listing at depth 0 enqueues its next page at depth 0 and its topics at depth 1.
- **Tests (model):** the seed values (patterns, budgets) and the ≤ 1 req/s guard.

### 3. Browser `IFetcher` (Infrastructure.Browser)
- **Port (Application):** `IBrowserFetcher` with the same `FetchAsync(FetchRequest, CancellationToken) → FetchResult`
  signature. `PoliteFetcher` routes on `site.FetchMode`: known site → in scope → **robots.txt (over HTTP, before every
  navigation)** → browser or HTTP fetch. `IFetcher` stays HTTP, for pages and robots.txt.
- **`PlaywrightBrowser`** (singleton, `IAsyncDisposable`): **one Chromium and one `IBrowserContext` per worker, reused.**
  - Started lazily on the first browser fetch, so a worker that only does HTTP crawls never starts Chromium.
  - Headless, with `--disable-dev-shm-usage` (Docker's 64 MB `/dev/shm` crashes Chromium).
  - Context: `UserAgent = Crawler__UserAgent`, locale `en-US`, and a route that **aborts `image`, `font` and `media`
    requests**.
  - Recreated on the next fetch if the browser disconnects.
- **`PlaywrightFetcher : IBrowserFetcher`** (one new page per navigation, closed afterwards; the context and its cache
  are kept):
  1. **Take one token** from `IRateLimiter` for the site's authority (`ISiteCatalog`; an unknown host throws the
     existing `UnknownSiteException`-equivalent refusal).
  2. Refuse right away if this worker already met a challenge on this authority (see the challenge rule).
  3. `GotoAsync(url, WaitUntil = DOMContentLoaded, Timeout = attempt timeout)`, then
     **`WaitForSelectorAsync(site.RenderReadySelector)`** within the same deadline. It never waits for network idle.
  4. **Challenge check:** if a challenge is detected, throw `BotChallengeException`.
  5. **Redirect check:** if the main response chain was redirected, or the final `page.Url` differs from the request
     after normalization, return a `Redirected`-style result with `RedirectLocation = final URL` and no body. The target
     then goes through scope, robots and the rate limit like any URL.
  6. Otherwise return status and lowercase headers from the main response, `Body = page.ContentAsync()` (the rendered
     DOM), and `ETag`/`LastModified` = null. Conditional requests make no sense for an app shell; change detection is
     the content hash (ADR 0009).
  7. A rendered body over `MaxResponseBytes` is treated like the HTTP path's too-large response.
- **Failure mapping into P5's classification** (no change to `FailureClassifier`):

  | Failure | Thrown as | Classified as |
  |---|---|---|
  | navigation or selector timeout | `System.TimeoutException` | Transient (delayed retry) |
  | `net::ERR_*` and browser or page crash | `HttpRequestException` | Transient |
  | bot challenge | `BotChallengeException` (new, in Application) | **Permanent**, so dead-lettered with the URL |

  - A 4xx/5xx main response is returned as a status, so `RetryPolicy` treats 429/503 exactly as on the HTTP path.
- **`SiteConfig.RenderReadySelector`** (nullable; required when `FetchMode` is `Browser`, a constructor guard): a CSS
  selector list that is present when the page has rendered (the listing's package cards, or a package page's name or
  not-found view, from step 1). Column `sites.render_ready_selector text NULL` (migration `AddBrowserFetching`).
- **No new settings:** the navigation deadline reuses `Crawler__AttemptTimeoutSeconds` (default 30 s), and the
  User-Agent reuses `Crawler__UserAgent`.
- **TestSite (no live sites in tests or demos):**
  - **`/js/{n}`:** an HTML page whose `#links` list is **empty in the raw HTML** and filled by an inline script after
    300 ms (links to `/js/{n+1}`, `/js/{n+2}` and an image `/js/pixel.png`).
  - **`/js/challenge`:** a page titled "Just a moment..." with a `#challenge-form`, for the challenge test.
  - **A `testsite-browser` alias site** (compose network alias, like `testsite-bench`): `Browser`, 5 req/s, prefix `/js`,
    depth 2, 50 pages, `RenderReadySelector = "#links a"`. Seeded in `AddBrowserFetching`.
- **Tests, new project `tests/Scraper.Infrastructure.Browser.Tests`** (`[BrowserFact]`, skipped unless
  `SCRAPER_TEST_BROWSER=1`). Each test starts TestSite's pages on a free loopback port with Kestrel, in the test process
  (TestSite's page HTML is shared through a small public class).
  - The raw HTTP body of `/js/1` has 0 links; the browser fetch of the same URL has the 2 links;
  - images are blocked (TestSite counts 0 hits on `/js/pixel.png`);
  - **exactly one rate-limit token per navigation** (a counting fake `IRateLimiter`);
  - a selector that never appears → `TimeoutException`; a 404 status is passed through;
  - `/js/challenge` → `BotChallengeException`, and no second navigation to that host;
  - a server redirect → a redirected result with the target and no body.
- **Tests, unit (no browser):**
  - `PoliteFetcher` routes `Browser` sites to `IBrowserFetcher` and `Http` sites to `IFetcher`;
  - robots.txt is checked before a browser fetch, and a disallowed URL is never navigated;
  - `FailureClassifier` treats `BotChallengeException` as permanent.
- **Tests, repo (model-test style):** the Dockerfile's `playwright/dotnet:v<x>` tag equals the `Microsoft.Playwright`
  version in `Directory.Packages.props`.
- **CI:** a step installs Chromium for the browser test project (`playwright.ps1 install --with-deps chromium`, from the
  build output) and sets `SCRAPER_TEST_BROWSER=1` for the test step.

### 4. Enable browser sites in `POST /crawls`
- Remove the `Unsupported` branch for `Browser` sites in `StartCrawl`. Keep the `Unsupported` result type only if
  something else still uses it; otherwise remove it and its 400 mapping in `CrawlEndpoints`.
- Tests: `StartCrawlTests` "browser site is unsupported" becomes "browser site starts a job"; the Api test (if any) is
  updated.

### 5. `ArtifactHubExtractor` (rendered DOM) and discovery
- **Documents:** package pages `/packages/{tekton-task|tekton-pipeline|argo-template}/{repo}/{name}`. Search pages give
  no document but are mined for links. Selectors are fixed from the step-1 fixtures, preferring `data-testid`
  attributes where the app has them.
- **Fields:**
  - `ArtifactHubPackageFields.Kind`: from the URL segment (`tekton-task`, `tekton-pipeline`, `argo-template`);
  - `Repository`, `Publisher`, `Version`, `License`: from the package header and details. The P8 probe's title
    `verify-enterprise-contract 0.1.0 · conforma/enterprise-contract` confirms the name, version, publisher and repo are
    in the DOM. The licence is nullable;
  - the title is the package's display name.
- **Blocks:**
  - the README container only: headings, paragraphs, lists and code, with **parameter tables as table blocks** (the
    existing cleaner handles the markdown-rendered `<table>`s);
  - the header's description as the first paragraph.
- **Kept out (volatile, not content):** stars, subscriptions, the views chart, "last year activity", the security report
  ("last scan …"), related packages and install/manifest tabs. Otherwise every crawl would make a new version.
- **Stars:** `ContentMetrics(Stars: n)`, written as a `MetricsSnapshot` outside the hash.
- **Concepts:** computed automatically by `DocumentValidator`/`ConceptTagger` from the title and blocks (tools such as
  kubernetes, helm, git, maven, docker), plus plugin ids from any `plugins.jenkins.io` links.
- **Fixtures (rendered, saved with the same launch options as the fetcher):**
  - search page 1;
  - one Tekton task (with a parameter table), one Tekton pipeline and one Argo template;
  - a synthetic copy of the task with only the star count changed (same hash, new metrics);
  - a synthetic copy with a README line changed (new hash).

  The static check compares every extracted field and table cell against the **rendered** fixture (the server HTML is
  an empty shell), with scripts stripped. `Fixtures/README.md` says how they were captured.
- **Discovery** (seed migration in this commit):
  - **Kinds:** Tekton tasks (7), Tekton pipelines (11) and Argo templates (18): CI/CD pipeline building blocks, on theme.
    Helm charts and the other ~20 kinds are deployment or tooling packages, off theme, and Helm alone has thousands.
  - **Seeds:** the existing relevance query `…/packages/search?kind=7&kind=11&kind=18&sort=relevance&page=N` for
    **N = 1–7**, i.e. 7 × 20 = **140 packages**.
    - Explicit seeds instead of following pagination: the subset is exact and reproducible, and a navigation costs the
      site 14–32 requests.
    - The 40-package margin over the 100-document target covers rejections and packages whose ranking shifts during the
      crawl.
  - **Scope:** prefixes `/packages/search`, `/packages/tekton-task`, `/packages/tekton-pipeline`,
    `/packages/argo-template`. This drops the related Helm charts (drift #6).
  - **Exclusions:** `ExcludedPathPatterns` for any filter or facet anchors step 1 finds on search pages (e.g.
    `/packages/search*ts_query=`), so only the seeded search pages are fetched. Version sub-pages sit at depth 2 and
    aren't followed.
  - **Limits:** `maxDepth 1`, `maxPages 160`.
  - **Time: 147 navigations ÷ 0.2 req/s ≈ 12.5 min** (plus one HTTP robots.txt request). Rendering takes about 2–4 s,
    less than the 5 s token spacing, so the rate limit sets the pace.
- **Tests:**
  - extractor fields, blocks and the parameter table;
  - the volatile parts are excluded;
  - search and not-found pages give no document;
  - the static check;
  - stars changed → same hash, different metrics; README changed → new hash;
  - validator acceptance;
  - store: the stars metric is written.

### 6. Demos and measurements
- **`scripts/demo-browser.sh`** (local, TestSite only, prints PASS/FAIL). A `testsite-browser` crawl from `/js/1` checks:
  - pages are discovered only through script-inserted links (≥ 10 pages at depth ≤ 2);
  - `page_fetches.fetch_mode = 'Browser'`;
  - 0 image hits in TestSite's HIT log;
  - the navigation rate stays ≤ 5 req/s (`tools/check-rate.sh`);
  - a crawl of `/js/challenge` dead-letters with "bot challenge".
- **`scripts/demo-live-sites.sh`** (live, manual, not CI; never during an announced Artifact Hub maintenance window).
  - **4 workers**, starting all three sites:
    - `artifacthub` (7 seeds);
    - `jenkins-community` (`/latest`, budget 600);
    - `jenkins-io` (budget 300).
  - **Checks:**
    - **≥ 100 valid documents per site**;
    - **forum ≥ 500 pages crawled**, with listing pages at depth 0 and topics at depth 1;
    - Artifact Hub documents with table blocks, and a stars snapshot per package;
    - 0 challenges, 0 `/u/` pages;
    - rejection reasons and the top concepts printed.
  - **Wall time:** about 20 min. The forum is the longest; each site's limit is independent.
- **Worker image and resources:**
  - the repo test from step 3 keeps the image tag equal to the package version;
  - record `docker image ls` (worker vs api size);
  - record `docker stats --no-stream` samples during the live run: idle worker, HTTP-only worker, rendering worker (with
    Chromium). Memory and CPU per worker go into the plan's Changes, the README and the report.
  - A memory limit is added to compose only if a measurement shows a need for one; the numbers decide.

### 7. Docs
- **New ADR 0015 "Browser fetching and pagination-aware depth".** The decisions below, the one-token-per-navigation
  refinement of ADR 0011, the redirect rule, the challenge rule, and the rejected alternatives.
- **Dated notes:** ADR 0005 (implemented in P9; see ADR 0015) and ADR 0011 (browser navigations take one token;
  sub-requests aren't counted).
- **`sites.md`:**
  - Artifact Hub terms result, maintenance rule, measured sub-requests per navigation, seeds and scope;
  - the forum's crawl shape (listings at level 0, 600 pages);
  - jenkins-io budget 300.
- **README:**
  - intro and status (P9);
  - target-sites table (Playwright is now live);
  - Manual testing steps: `demo-browser.sh`, `POST /crawls` for `artifacthub`, `demo-live-sites.sh` with the measured
    numbers, SQL for stars snapshots and depth per page kind;
  - the worker's measured memory and CPU.
- **CLAUDE.md:** the layout line for `Scraper.Infrastructure.Browser`, the TestSite `/js` pages and the
  `testsite-browser` alias, scripts, ADRs 0001–0015, and P9 ticked at close-out.
- **`docs/plans/README.md`:** P9 row (in progress → done at close-out). **CHANGELOG:** an entry in every commit.

## Decisions (each with one rejected alternative; recorded in ADR 0015)
| # | Decision | Rejected alternative |
|---|---|---|
| 1 | A separate `IBrowserFetcher` port; `PoliteFetcher` routes on `site.FetchMode` | A composite `IFetcher` that looks the site up again and dispatches: it hides the choice, and robots.txt (fetched through `IFetcher`) would go through the browser |
| 2 | One Chromium and one context per worker, started lazily; one page per navigation | A browser per navigation: a 1–2 s start each time and no shared cache. Reusing one page: SPA state and memory leak between packages |
| 3 | **One rate-limit token per navigation**; the 14–32 sub-requests are covered by the low rate (0.2 req/s) | A token per sub-request: a single page would wait 3–6 s for its own scripts and API calls, timeouts would fire, and Chromium's internal requests can't be cleanly paused anyway |
| 4 | Wait for a per-site `RenderReadySelector`, not network idle (ADR 0005) | `NetworkIdle`: slow, and never reached on pages with analytics or polling |
| 5 | Redirects (HTTP or client-side) are reported as `Redirected`, so the target is re-checked | Using the redirected page's content as is: an unchecked URL's content would be stored under the requested URL |
| 6 | Map browser failures onto existing exception types (`TimeoutException`, `HttpRequestException`) plus a new `BotChallengeException` | Making `FailureClassifier` reference Playwright: Infrastructure would depend on the browser library, against the dependency rule (only the Worker references it) |
| 7 | Listing pages don't add depth: `PaginationPathPatterns` in `SiteConfig` plus a pure `ChildDepth` rule | Hard-coding `?page=` for the forum in `ProcessCrawlTask`; or `maxDepth 20`: depth 20 would also follow topic → topic links twenty levels deep |
| 8 | Artifact Hub discovery from **explicit search-page seeds (pages 1–7)** | Following its pagination with a pagination pattern: search pages carry filter state, and each extra navigation costs the site 14–32 requests, so an exact, reproducible subset is safer |
| 9 | No conditional requests (`ETag`/`Last-Modified`) for rendered pages | Sending them: the server's 304 is about the app shell, not the package data loaded by the API |
| 10 | Chromium with `--disable-dev-shm-usage` | Compose `ipc: host`: it shares the host's IPC namespace (weaker isolation) |
| 11 | Reuse `Crawler__AttemptTimeoutSeconds` for the navigation deadline | A new `Crawler__NavigationTimeoutSeconds`: one more setting with the same meaning (time for one attempt) |
| 12 | Browser tests start the pages in-process (Kestrel on a free port), gated by `SCRAPER_TEST_BROWSER` | Testing against the compose `testsite` container: not reachable from the test host (no published port), and CI runs tests without compose |
| 13 | Raise jenkins-io's budget to 300 for 100+ documents | Rewriting slash-less links before fetching: a URL rule tailored to one site, which goes against P8's lesson to keep URLs exactly as served |

## Bot-challenge rule
- **Detection, generic:**
  - title `Just a moment...` or `Attention Required! | Cloudflare`;
  - a `cf-mitigated: challenge` header;
  - `#challenge-form`;
  - an iframe from `challenges.cloudflare.com`, hCaptcha or reCAPTCHA.
- **What the fetcher does:**
  - throws `BotChallengeException`, a permanent failure, so the URL is dead-lettered with "bot challenge";
  - this worker stops navigating to that host; later URLs are refused without a request.
- **It never tries to solve, wait out, rotate or hide anything.**
- **The operator stops the crawl and switches to the fallback:**
  - pause Site B;
  - record the challenge in `sites.md` ("Ruled out (current theme)");
  - pick a replacement JS-rendered site with the same compliance procedure. No fallback is pre-verified; any candidate
    gets its own robots, terms and headless check first.
- **Never bypass.**

## Crawl-time estimates (pages ÷ rate)
| Site | Pages | Rate | Time |
|---|---|---|---|
| Artifact Hub | 7 search + 140 packages = 147 navigations | 0.2 req/s | ≈ 12.5 min |
| Jenkins forum | 600 (≈ 20–25 listings + ≈ 575 topics) | 0.5 req/s | 20 min |
| jenkins.io | 300 (≈ 115 documents, the rest mostly 301s) | 1 req/s | 5 min |
| All three in parallel (4 workers) | | independent limits | ≈ 20 min wall time |

## Files touched
- **Domain:** `Sites/SiteConfig.cs` (`PaginationPathPatterns`, `RenderReadySelector`, `IsListingPage`, `ChildDepth`).
- **Application:** `Crawling/{IBrowserFetcher (new), BotChallengeException (new), PoliteFetcher, ProcessCrawlTask,
  StartCrawl}.cs`.
- **Infrastructure:**
  - `Crawling/FailureClassifier.cs`;
  - `Content/ArtifactHubExtractor.cs` (new);
  - `Persistence/Configurations/{SiteSeed, SiteConfigConfiguration}.cs`;
  - migrations `AddPaginationPatterns` and `AddBrowserFetching` (plus the Artifact Hub seed change in step 5's migration);
  - DI (`AddCrawler`: the extractor; `PoliteFetcher` wiring).
- **Infrastructure.Browser:** `PlaywrightBrowser.cs`, `PlaywrightFetcher.cs`, `BrowserChallenge.cs` (detection),
  `BrowserServiceCollectionExtensions.cs` (`AddBrowserFetching()`).
- **Worker:** `Program.cs` (`AddBrowserFetching()`). **Api:** `CrawlEndpoints.cs` (if the 400 mapping goes).
- **TestSite:** `Program.cs` (`/js/{n}`, `/js/pixel.png`, `/js/challenge`) and a public page-HTML class. **Compose:** the
  `testsite-browser` network alias.
- **CI:** `.github/workflows/ci.yml` (Chromium install, `SCRAPER_TEST_BROWSER`).
- **Tests:**
  - new project `tests/Scraper.Infrastructure.Browser.Tests` (added to the solution);
  - Domain `SiteScopeTests`/new `PaginationDepthTests`;
  - Application `PoliteFetcherTests`, `ProcessCrawlTaskTests`, `StartCrawlTests`;
  - Infrastructure `ArtifactHubExtractorTests` (new), `FailureClassifierTests`, `ModelTests`, the store test, the
    Dockerfile/package version test;
  - fixtures `artifacthub/*` (+ `Fixtures/README.md`).
- **Scripts:** `scripts/demo-browser.sh`, `scripts/demo-live-sites.sh` (new).
- **Docs:**
  - `docs/decisions/0015-browser-fetching-pagination-depth.md` (new);
  - ADRs 0005 and 0011 (dated notes);
  - `docs/compliance/sites.md`, README, CLAUDE.md, `docs/plans/README.md`, `docs/CHANGELOG.md`;
  - this plan.

## Done criteria
- `sites.md` has the Artifact Hub rendered-check results (no challenge), the terms result (or `TODO: verify`), and the
  maintenance rule.
- Browser sites are fetched only through Playwright; HTTP sites never start Chromium. `POST /crawls` accepts
  `artifacthub`.
- **Live (`demo-live-sites.sh`):**
  - **≥ 100 valid documents for each of Artifact Hub, the forum and jenkins.io**;
  - **the forum crawl reaches ≥ 500 pages**;
  - 0 challenges, 0 `/u/` pages;
  - Artifact Hub stars recorded as snapshots;
  - parameter tables stored as table blocks.
- `demo-browser.sh` PASSes (links found only after rendering, images blocked, rate ≤ the limit, the challenge
  dead-lettered).
- Worker memory and CPU are measured and recorded; the image tag equals the package version (tested).
- All tests pass locally (integration and browser variables set) and in CI; format and Release build are clean.
- ADR 0015 is written; CHANGELOG, README, CLAUDE.md, `sites.md` and the plan index are updated.

## Risks
- **Artifact Hub markup changes** (React app): breakage shows up as rejection reasons or selector timeouts (retries,
  then the DLQ). `data-testid` selectors are preferred, and fixtures pin today's DOM.
- **A challenge appears later:** the challenge rule above. The crawl stops; nothing is bypassed.
- **Hidden load from sub-requests:** 0.2 req/s × up to 32 requests ≈ 6 requests per second to artifacthub.io at peak
  (about one every 160 ms) while a crawl runs. The report states this honestly; the crawl is small (147 navigations) and
  never runs during maintenance.
- **Chromium memory in containers:** measured in step 6. `--disable-dev-shm-usage` avoids the `/dev/shm` crash. With 4
  workers, every worker may start Chromium; a limit is added if the numbers call for one.
- **Ranking shifts during the crawl** (relevance sort): a package can move between pages, and another may be missed. The
  140 candidates leave room for that.
- **Forum duplicate listing URLs** (drift #10) and redirects eat budget: the 600 budget leaves 100 pages of margin;
  measured.
- **Budget order:** budget is reserved at discovery, so early listings claim most of it. Fine for "500+ pages", but the
  topic mix favours recent topics. The report says so.
- **CI time:** installing Chromium adds about 1 min. Browser tests are few and gated.
- **The maintenance window (30 Nov, 07:00–11:00 UTC)** overlaps working time tomorrow; live steps are scheduled
  around it.

## Changes
- **2026-11-29: plan saved.** The `save-plan` skill isn't available in this session, so the approved plan was written to
  this file directly (as for P6–P8).
- **2026-11-29: step 1, Artifact Hub compliance check (16:30–17:00 UTC, outside the 30 Nov maintenance window).**
  - **Setup:** a throwaway console (scratchpad, not committed), built with `dotnet/sdk:10.0` and run in
    `playwright/dotnet:v1.65.1-noble`: our User-Agent, `--disable-dev-shm-usage`, images, fonts and media aborted,
    `DOMContentLoaded` then a selector wait (never network idle). 9 navigations in total.
  - **No challenge** on any page: search (seed query and Argo-only), 3 Tekton tasks, 1 Tekton pipeline, 1 Argo template,
    a non-existent package, `/terms`. All answered 200 (the app shell; a missing package is also 200).
  - **Requests per navigation:** search 13–14, package 22–33, not-found 9, `/terms` 8. All to `artifacthub.io` except 2
    per package page to `cncf.github.io`.
  - **Ready selectors (for `RenderReadySelector`):**
    - search page: package anchors `a[href^='/packages/tekton-']`/`a[href^='/packages/argo-']` (about 2 s);
    - package page: `[data-testid='readme']` (0.8–1.3 s);
    - not-found: only CSS-module classes (`_noDataWrapper_…`), so `[class*='noDataWrapper']`. Without it, a missing
      package would time out and be retried five times.
    - `[data-testid='mainPackage']` is **not** usable: the not-found view has it too.
  - **Search pages carry no `/packages/search` anchors:** pagination is `<button>`s ("Open page 2"), and filters are
    checkboxes. **So no exclusion patterns are needed for search pages**, and explicit seeds are the only way to reach
    later pages (decision 8 confirmed). 22 pages × 20 for the three kinds on 2026-11-29, so the 7-page seed is a subset.
  - **Package pages link outside the three kinds:** related Helm charts, KCL modules, Tekton step actions, plus one
    absolute `…/packages/search?kind=7&repo=…` link. The narrowed prefixes keep the first three out; the search link
    sits at depth 2 and isn't followed. In-page README anchors (`#parameters`) normalize to the page itself.
  - **Argo templates: only 11 packages exist** (one search page, all from `artifacthub/sample-templates-catalog`), so
    the subset is mostly Tekton.
  - **README tables:** the Tekton catalog READMEs (`tekton-catalog-tasks/git-clone`), the Red Hat pipeline and the Argo
    template have **no tables** (parameters are bullet lists). **Red Hat's task READMEs do:** `redhat-tekton-tasks/buildah`
    has 3 (Workspaces, `Param | Type | Default | Description` with 9 rows, Results), and `openshift-client` has 2. Step 5
    uses `buildah` as the table fixture; "parameter tables as table blocks" holds where publishers write tables.
  - **Fields in the rendered DOM:** the page title `<name> <version> · <publisher>/<repository>` (e.g.
    `git-clone 0.10.0 · tektoncd-legacy/tekton-catalog-tasks`), `data-testid` hooks `repoLink`, `starBadge`, `versions`,
    `keywords`, `readme`, `lastViews`, `lastYearActivity`. **No licence is shown for the sampled packages**, so `License`
    stays nullable. Volatile parts seen: stars, the views chart, last-year activity, the security report ("last scan …",
    vulnerability counts), related packages.
  - **robots.txt:** still 200 `text/html` (no rules).
  - **Terms:** the LF Terms of Use are the "Terms and Conditions of Use for the Linux Foundation's Web Sites"; the
    footer source (`artifacthub/hub`, `web/src/layout/navigation/Footer.tsx`) states "© The Linux Foundation. All rights
    reserved." with LF privacy and trademark links. **So the LF terms apply; the `TODO: verify` is resolved.** The
    repository has no other terms document. Nothing forbids crawling or AI use, so the stop condition wasn't triggered.
  - **Maintenance:** the banner still announces 30 Nov 2026, 07:00–11:00 UTC. The rule "never during an announced window;
    check the banner first" is in `sites.md`.
  - The rendered pages are kept in the scratchpad for step 5's fixtures. They're re-captured there with the real
    fetcher's options, so nothing from the throwaway console is committed.
- **2026-11-29: step 2, pagination-aware depth.**
  - As planned: `SiteConfig.PaginationPathPatterns` (robots syntax, must start with `/`), `IsListingPage`, `ChildDepth`
    (pure Domain); `ProcessCrawlTask.ChooseChildrenAsync` computes the depth per link. Redirect targets keep the parent's
    depth, as before. Discovery order is kept explicitly (a list next to the depth map), because it decides which links
    get the remaining budget.
  - **Seeds:** forum patterns `/latest` and `/c/`, budget 600; jenkins.io budget 300 (migration `AddPaginationPatterns`).
  - **A consequence the plan didn't list:** `demo-content.sh` started the forum from two listing pages and waited for the
    job to finish. Now that listings don't add depth, that job pages on to its 600-page budget (20 minutes) and would
    exceed the demo's 900 s wait. The demo now **cancels the forum job once 40 topics are stored** (a cancelled job's
    remaining tasks are skipped without a request; `ProcessCrawlTask` already did this), and prints forum pages per
    depth. The full 600-page crawl stays in step 6's `demo-live-sites.sh`. Cancelling is a direct SQL update in the
    script: there's no cancel endpoint yet, and adding one is P10's API work, not this step's.
  - **Live check (`demo-content.sh`, 2026-11-29, 2 workers, 420 s):**
    - jenkins.io: 300 pages → **201 documents** (budget 300), with table and code blocks; 0 rejections.
    - Forum: **listing pages at depth 0: 16, topics at depth 1: 42** when the job was cancelled at 42 topics. So the rule
      works live: the crawl paged through `/latest` and category listings without leaving depth 0.
    - By then the forum job had **reserved 35 listing tasks (29 category listings, 6 `/latest` pages) and 304 topics**: about
      one listing per nine pages. So the 600 budget should give about 60 listings and 540 topics, enough for 500+ pages
      and 100+ documents.
    - **One check failed, a false positive:** "blocks with an image URL" found 3 jenkins.io blocks. All are on
      `/doc/pipeline/steps/badge/`, where the Badge plugin names its icons (`addBadge icon: 'completed.gif'`); they are
      text, not image URLs. The check now matches `https?://….(png|jpe?g|gif|svg)`. Re-run on the same two jobs it
      gives 0 / 0, and a positive control (`https://example.com/a/b.png`) still matches. The demo wasn't re-run in full
      (7 more minutes of live load for the same data).
  - The forum crawl was cancelled, so 281 of its reserved tasks were skipped without a request.
  - Verified: full suite 446 passed, 0 skipped (183 Domain, 106 Application, 157 Infrastructure); format and Release
    build clean; the migration applied to the dev database (`sites` shows the new patterns and budgets).
- **2026-11-30: step 3, the Playwright fetcher.**
  - As planned: the `IBrowserFetcher` port and `PoliteFetcher` routing; `PlaywrightBrowser` (lazy, reused, restarted on
    disconnect); `PlaywrightFetcher` (one token per navigation, `DOMContentLoaded` + selector in one deadline, challenge
    and redirect checks, error statuses as statuses); `BrowserChallenge`; `AddBrowserFetching()` in the Worker; the
    `RenderReadySelector` column and guard; TestSite `/js` pages and the `testsite-browser` alias; CI installs Chromium.
  - **Differences from the plan:**
    - **Playwright for .NET reports timeouts as `System.TimeoutException`**, not as a Playwright exception. They're already
      transient; the fetcher rethrows them with the URL and the deadline. Other `PlaywrightException`s become
      `HttpRequestException`.
    - **`UnknownSiteException` and `ResponseTooLargeException` moved to Application** (next to `BotChallengeException`):
      the browser project references only Application, and it has to throw the same types `FailureClassifier` treats as
      permanent. The plan only said "the existing refusal".
    - **Service workers are blocked** in the browser context, so every request passes through the image/font/media route.
    - **Browser options are their own class** (`BrowserOptions`, read from `Crawler__UserAgent` and
      `Crawler__AttemptTimeoutSeconds`), because `CrawlerOptions` lives in Infrastructure. Two framework packages were added
      (DI and configuration abstractions, 10.0.15) for `AddBrowserFetching`.
    - TestSite gained two more pages than planned: `/js/static` (never renders, for the timeout test) and
      `/js/client-redirect` (the page replaces its own URL, for the client-side redirect test).
    - **Artifact Hub's selector:** `[data-testid='readme'], [class*='noDataWrapper']` plus search cards
      `a[href^='/packages/tekton-']`/`a[href^='/packages/argo-']` **excluding `relatedPackageLink`**. On the step-1 pages
      the only other package anchors on a package page are README-internal (`#parameters`), which exist only once the
      README is rendered, so the card selector can't fire before the content. Seeds and scope change in step 5.
  - **Verified:**
    - The browser tests pass in a real headless Chromium: 16 (9 browser, 7 detection), four runs in a row, about 18 s per
      run. Before Chromium 1255 was installed locally, every browser test failed with "Executable doesn't exist", surfaced
      as a transient `HttpRequestException`: the mapping works for a missing browser too.
    - Full suite with the integration variables: Domain 184, Application 109, Infrastructure 160, Browser 16; 0 failed.
      Format and Release build clean.
    - Stack rebuilt: migration `AddBrowserFetching` applied; the worker starts with the browser fetcher registered;
      the worker image ships `chromium-1255` (the build Playwright 1.65.1 drives) and runs as `pwuser`; TestSite serves
      `/js/1` with an empty link list.
    - A crawl through the queue in compose needs step 4 (`POST /crawls` still refuses browser sites); `demo-browser.sh`
      (step 6) runs it end to end.
- **2026-11-30: step 4, browser sites in `POST /crawls`.**
  - As planned: the `Browser` branch in `StartCrawl`, the `Unsupported` result (nothing else used it) and its 400 mapping
    in `CrawlEndpoints` are removed. The test "browser sites are not supported yet" became "browser sites start a job
    like HTTP sites".
  - **The first compose crawl found a deployment bug the tests couldn't:** `POST /crawls {"siteId":"testsite-browser"}`
    dead-lettered its seed with `Win32Exception (13): … '/app/.playwright/node/linux-arm64/node' … Permission denied`.
    Playwright starts a bundled Node.js driver; in the image it was `-rwxr--r-- root`, and the worker runs as `pwuser`.
    The browser tests run on the host, so they never saw it. **Fix:** the Dockerfile runs
    `chmod a+rx /app/.playwright/node/*/node` before `USER pwuser`; the files stay owned by root (it belongs to step 3's
    work, committed here because this step found it).
    - The failure was dead-lettered at once, not retried: `Win32Exception` is "unknown" to `FailureClassifier`. Kept as
      is: a broken browser install is a deployment bug that retrying can't fix, and the dead-letter entry shows it.
  - **Re-run after the fix (compose, 1 worker):** the job completed with 5 pages, all `fetch_mode = Browser`: `/js/1`
    (depth 0), `/js/2`, `/js/3` (depth 1), `/js/4`, `/js/5` (depth 2). These links exist only after the script runs.
    TestSite's log shows one request per page, `robots.txt` once (over HTTP) and **0 requests for `/js/pixel.png`**
    (images blocked). The plan's "≥ 10 pages" for the demo was wrong: depth 2 from `/js/1` reaches exactly 5 pages
    (1 + 2 + 2, `/js/4` is linked twice), so `demo-browser.sh` expects exactly 5.
  - Verified: Application tests 109 passed; format and Release build clean.
- **2026-11-30: step 5, the Artifact Hub extractor and discovery (17:15–17:45 UTC, outside the maintenance window).**
  - **Fixtures captured with the worker's own `PlaywrightFetcher`** (a throwaway console referencing the browser project,
    our User-Agent, one navigation every 5 s, 18 navigations over three captures), not with the step-1 console. The
    first capture showed why that matters: the fetcher returns as soon as the ready selector matches, and the pages had
    **no star count**. Stars come from a later API call; the step-1 pages had them only because that console waited
    2.5 s more.
  - **Ready selector, changed twice:**
    - waiting for README **and** star count: `body:has([data-testid='readme']) div:has(button[aria-label='Star package']) > span.badge`;
    - the second capture still had no stars, because the search-card part matched the README's in-page anchors
      (`/packages/tekton-task/…#workspaces`) first. Cards now exclude `[href*='#']`.
    - The third capture had README, stars and tables on every package page (about 1.3 s per page).
  - **Fields, one source each:**
    - name, version, publisher and repository from the page title (`buildah 0.8.0 · red-hat/redhat-tekton-tasks`);
    - the display name from the header (`.h3` in `mainPackage`);
    - the kind from the URL;
    - the licence from the details' "License" entry: only the Argo template has one (`Apache-2.0`), as step 1 saw;
    - stars from the badge next to "Star package".
    - Blocks are the description plus the README; nothing else on the page is read.
  - **The static check found real content loss:** Artifact Hub renders the README's in-page links as `<button>`s
    ("see **Using basic-auth Credentials** below"), and the cleaner drops buttons as page chrome. So the sentence lost its
    link text. The extractor now turns README buttons into text before cleaning, and a test pins the sentence.
  - **The not-found view is a rejection** ("package not found"), not "no document": a package that disappears should
    show up in `document_rejections`.
  - **Discovery as planned:**
    - seeds: search pages 1–7 of `kind=7&kind=11&kind=18&sort=relevance`, written in the normalized (sorted) query form;
    - prefixes: `/packages/search` plus the three kinds;
    - depth 1, budget 160 (migration `UpdateArtifactHubDiscovery`).
    - No exclusion patterns: step 1 found no search links on search pages.
  - **Extraction on the fixtures:**
    - `buildah`: 16 blocks with 3 tables (`Param | Type | Default | Description`, 9 rows), 1 star;
    - `git-clone`: 55 blocks, parameters as a list, 12 stars, concepts git, github, gitlab, kubernetes, tekton, …;
    - the pipeline: 45 blocks, 4 stars;
    - the Argo template: 7 blocks, `Apache-2.0`.
    - All validate.
  - The store test for `stars` already existed (P8), so no new store test.
  - Verified: full suite 486 passed, 0 skipped (Domain 184, Application 109, Infrastructure 177, Browser 16); format and
    Release build clean.
- **2026-11-30: step 6, demos, the live run and what it found (17:25–19:10 UTC).**
  - **`demo-browser.sh` PASS (41 s).** Two checks were the script's own mistakes on its first run, and were fixed:
    - robots.txt was 0 requests, not 1: it's cached in Redis for 24 h, so the check is "at most 1";
    - the closest gap between navigations measured at the server was 0.13 s. Tokens are 0.2 s apart, but opening a page
      takes a varying time after the token, so server-side gaps jitter. The check now uses the busiest 1-second window,
      like `tools/check-rate.sh` (3 navigations, limit 5).
    - The plan's "≥ 10 pages" was corrected to exactly 5 in step 4.
  - **`demo-live-sites.sh`, first run (4 workers, 47.6 min): all done criteria met, one FAIL.**
    - Artifact Hub: 145 pages, **136 documents**, 2 rejections, 1 dead letter.
    - Forum: **600 pages** (49 listings at depth 0, 551 topics at depth 1), **551 documents**, 0 rejections.
    - jenkins.io: 300 pages, **219 documents**, 30 rejections (all `/doc/developer/…`: the developer guide has another
      layout, as P8 saw for its index. Reported, not stored; left as is).
    - Artifact Hub table blocks present; 0 challenges; 0 `/u/` pages.
    - Top concepts across the three sites: github 330, docker 207, credentials 193, agent 191, kubernetes 154, git 150,
      tekton 122.
    - Workers: memory median about 280 MiB, max 298–463 MiB; CPU max 54–65 %, median 0 % (they mostly wait for tokens).
    - Image sizes: worker 5.71 GB on disk (1.5 GB compressed; the Playwright base image ships Chromium, Firefox and
      WebKit), API 116 MB compressed. No compose memory limit is needed at these numbers.
    - **FAIL: 3 packages had no stars snapshot.**
  - **Cause of the FAIL: the ready selector matched too early on some packages.**
    - Packages with a README: an in-page `#` anchor or a README link to another package matched the "search card" part.
    - Packages without a README ("This package version does not provide a README file") never match
      `body:has([data-testid='readme'])`. So 2 were rejected early (via an anchor) and 1 (`collect-keyless-params`) timed
      out five times and was dead-lettered.
    - **Fix:** a package page is ready when its star count shows. Stars come from the last API call (README before
      stars on all 12 captured packages), and they also exist without a README. Card matches exclude README links and
      `#` anchors (migration `FixArtifactHubReadySelector`).
    - Rejection reason "no README (the publisher provides none)", fixture `task-no-readme.html`, test.
    - Verified on exactly the affected packages with the real fetcher before the code change.
  - **Artifact Hub alone after the fix, two runs (4 workers):**
    - 136 documents, **every one with a stars snapshot**, 3 "no README" rejections, 0 dead letters, **0 new versions**
      on re-crawl (star counts don't create versions).
    - The first run took **27.1 min** because of four pauses (239, 306, 62 and 307 s) in which no worker finished a page,
      with no errors and no retries. The worker logs were lost when the script recreated the workers.
    - A **logged** re-run took **12.1 min**, matching the 12.5-minute estimate: 146 navigations, median gap 5.0 s, max
      8 s, no errors, no retries, 0 new versions. **The pauses weren't reproduced and their cause isn't known**; recorded
      as a risk, not explained away.
  - **The estimates were per site, the run was shared.** Artifact Hub took 47.5 min in the three-site run vs 12.1 alone:
    with one queue and prefetch 1, a worker holding an Artifact Hub task waits up to 5 s for that site's token while
    forum and jenkins.io tasks queue behind it (head-of-line blocking; ADR 0011 already named the frontier's job to
    spread work). Not fixed in P9: crawl time isn't a done criterion. It belongs to the benchmark/frontier work (P12, or
    a plan of its own), and the README says so.
  - Extra live load from these checks: three Artifact Hub crawls of 146 navigations each (all at 0.2 req/s, outside the
    maintenance window) and 6 + 6 capture navigations.
- **2026-11-30: step 7, docs.**
  - ADR 0015 written (decisions, rejected alternatives, consequences with the measured numbers and the head-of-line
    finding); dated notes in ADR 0005 and ADR 0011.
  - CLAUDE.md:
    - site table: Artifact Hub rendered, search pages seeded; the forum's listings at depth 0, 600 pages;
    - compliance line: Artifact Hub maintenance windows;
    - layout: the browser project, `ArtifactHubExtractor`, TestSite `/js` and `testsite-browser`, the new scripts;
    - the test variables and ADRs 0001–0015.
    - P9 stays unticked until the close-out after the merge, as for earlier plans.
  - `sites.md`: the forum's crawl shape and budget, jenkins.io's budget 300 (Artifact Hub's row was updated in step 1).
  - README (in step 6's commit, with the scripts it documents):
    - status and target sites;
    - a "checking P9 before P10" table at the top of Manual testing;
    - step 11 (by hand, `demo-browser.sh`, `demo-live-sites.sh` with the measured output, SQL);
    - troubleshooting rows; ADR range.
  - Plan index: P9 in progress (pending PR).
  - **Done criteria, all met:**
    - `sites.md` has the rendered check, the terms result and the maintenance rule;
    - browser sites are fetched only through Playwright, and HTTP-only workers never start Chromium (test);
    - `POST /crawls` accepts `artifacthub`;
    - live: ≥ 100 valid documents per site (136 / 551 / 219), forum 600 pages, 0 challenges, 0 `/u/` pages, stars
      snapshots for every package (after the selector fix), README parameter tables as table blocks;
    - `demo-browser.sh` PASS;
    - worker memory and CPU measured; image tag = package version (tested);
    - 487 tests pass (integration and browser variables set), format and Release build clean;
    - ADR 0015 and the docs updated.
    - CI with the browser tests runs on the first push of this branch.
  - **Open points for later plans:**
    - head-of-line blocking across sites (frontier / P12);
    - the unexplained pauses in one Artifact Hub-only run;
    - the jenkins.io developer guide's other layout (30 rejections per 300 pages);
    - the forum's duplicate listing URL forms (49 listings for 551 topics: the waste is small, so no normalization rule).
- **2026-12-01: README diagrams (requested after the PR was opened).**
  - Seven Mermaid diagrams added to the README: the architecture (Docker Compose services with a numbered task path, and
    the .NET projects with the dependency rule) in a new "Architecture" section; the crawl sequence (replacing the ASCII
    sketch), the database ER diagram (from the live schema's foreign keys and unique indexes), a task's life (statuses,
    retry tiers, dead letter, manual retry), the forum's pagination-aware depth and the browser fetch path, in Manual
    testing.
  - A new CLAUDE.md "README diagrams rule": every plan updates the affected diagrams in the same commit and sets the
    architecture's "current as of" line.
  - Verified: every diagram parsed and rendered with Mermaid 11.4.1 in headless Chromium, and the renders were checked by
    eye. The first architecture layout was replaced by a top-to-bottom one, because a line crossed Redis and its label
    sat next to the wrong box.
  - No CHANGELOG entry, at the user's request.
- **2026-12-01: closed out.** PR #7 was merged by rebase on 2026-12-01 (`63e6d3a`…`728bd70` on `main`; same tree as the
  branch). The CHANGELOG's `Unreleased` items moved to `[P9 · M3] JS rendering and pagination: 2026-12-01 (PR #7)`;
  CLAUDE.md ticks P9 and the plan index marks it done.
