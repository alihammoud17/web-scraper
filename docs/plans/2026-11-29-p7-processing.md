# P7: Processing (cleaning, extractors, validation, change detection and versioning)

- **Date:** 2026-11-29
- **Milestone:** M3 Content pipeline
- **Branch:** `p7-processing` (from `main` at `43cd35b`)
- **Goal:** Turn every successful fetch into a validated, structured, versioned document, using only selectors,
  parsers and rules (no LLM or AI extraction). Replace Site A (GTACars.net → GTA BOOM) first.
- **Status:** done (PR #5)
- **Approval:** approved in plan mode (2026-11-29)

## Context
M2 left a crawler that fetches, stores raw HTML (`page_fetches.raw_html`), links and crawl state, but **no content**.
`documents`, `document_versions`, `content_blocks` and `metrics_snapshots` exist (P3) and are empty. The hash model
(ADR 0009, `DocumentContent.ComputeHash`) exists, but nothing calls it. P7 adds the content pipeline:
**clean → extract → validate → hash → version**, inside P5's ack-after-commit guarantees. It also adds the incremental
re-queue that lets disappeared pages be marked removed, and it completes brief Task 1.5 (unit tests for HTML cleaning and
change detection). Playwright, the new Site B (Plebmasters Forge) and pagination-aware depth belong to P8.

## Drift check (2026-11-29)
| # | Finding | Effect on P7 |
|---|---|---|
| 1 | Site A is still `gtacars` in `SiteSeed.cs`, `GtaCarsFields`, `DocumentKind.Vehicle`'s comment, the jsonb discriminator, CLAUDE.md, README, `sites.md` and the tests (`DocumentContentHashTests`, `ModelTests`, the robots fixture `gtacars.txt`) | Step 1 replaces it. The local DB has **no** `gtacars` jobs or pages and 0 documents, so removing the seed row is safe (RESTRICT would block it otherwise) |
| 2 | GTA BOOM re-verified live (2026-11-29). Terms: "Any non-user generated content (i.e. our content) is licensed under a Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International License"; users license submissions to GTA BOOM; no robots/scraping/bot/AI clause; no date. robots.txt: matches the planning chat **plus** `Allow: /api/cheats/`, `Disallow: /newsletter/` and two `Sitemap:` lines | Recorded in `sites.md` (step 1) |
| 3 | GTA BOOM's specs are **`<dl>` label/value lists** under `<h2>` sections ("Technical Specifications", "Performance & Matchups", "Buy"), **not `<table>`s**. The raw HTML (535 KB, Next.js App Router streaming `self.__next_f`, no `__NEXT_DATA__`) contains every value: `h1#vehicle-detail-heading` "Truffade Adder", price "$1,000,000" labelled "Online price", class "Super", "126.3 mph / 203.2 km/h", "1:04.365" | The cleaner turns each `<dl>` into a `TableBlock` (header `["Spec", "Value"]`, one row per `dt`/`dd`): label/value pairs *are* a two-column table, and it keeps the "tables as rows and columns" content type. Static: confirmed by the raw-response test |
| 4 | The GTA BOOM database lists **48** vehicles per page (not 49), **717** vehicles in 15 pages; pagination is a plain "Next" link `/gta-v-vehicles-database-1fbe/page/N`, plus one `?view=list` variant. **Vehicle pages link to no other vehicles** | Vehicles are reachable only through database pages, which drives the limits (step 1) |
| 5 | GTA BOOM vehicle pages have **no comment or Q&A markup** in the raw HTML | The "never store comments" rule is enforced by scoping plus a cleaner rule, and a test asserts that no comment text reaches a block |
| 6 | GTA5-Mods (live, 2026-11-29, no challenge): JSON-LD `CreativeWork` (`name`, `author`, `datePublished`, `dateModified`); title `h1` with child `span.version`; `span.num-downloads`, `span.num-likes`; tags `#tag-list a[href^="/all/tags/"] .label`; description `.file-description .description-body` (`<br>`-separated); comments `#comments_tab`; downloads `a.btn-download` and `/download/` links. Listing: 20 cards (`.file-list-obj`), pages `/vehicles/N` up to 884 | Selectors fixed below. **There is no "replaces" field**: the only signal is the `Replace` / `Add-On` tag (and titles). P7 stores the tags and doesn't guess the replaced vehicle |
| 7 | GTA5-Mods is seeded at **depth 2**, and a listing page links to ~17 tag pages and ~10 sort/period pages. Depth 2 reaches the 1000-page budget (≈ 35 min) | For P7, `gta5mods` max depth → **1** (listing seeds → mod pages). P8 replaces it with pagination-aware depth |
| 8 | `DocumentVersion` has no **version number** and `documents` no "newest fetch wins" guard | Migration adds `document_versions.version_number` and `documents.last_processed_at` (step 7) |
| 9 | Incremental crawls only send validators; `StartCrawl` enqueues seeds only (`StartCrawl.cs:45-56`) | Step 8 re-queues known pages |
| 10 | `sites.md` says Site B is "being replaced" without naming the replacement; the planning chat chose **Plebmasters Forge** | Noted in the plan index as P8's Site B; its compliance check is P8's first step |
| 11 | ADR 0010 names `GtaCarsFields` and the `gtacars` key | ADR 0013 records the rename. ADR 0010's text is kept (history) |

## Steps (one commit each; each updates `docs/CHANGELOG.md`)
- [x] 1. `feat(sites): replace Site A GTACars with GTA BOOM`
- [x] 2. `feat(domain): add version numbers, rejections and test-site fields`
- [x] 3. `feat(application): add processing ports, validator and in-transaction processing`
- [x] 4. `feat(infrastructure): add AngleSharp HTML cleaner`
- [x] 5. `feat(infrastructure): add GTA BOOM extractor with raw-response fixtures`
- [x] 6. `feat(infrastructure): add GTA5-Mods extractor with raw-response fixtures`
- [x] 7. `feat(infrastructure): store documents, versions, metrics and rejections idempotently`
- [x] 8. `feat(application): re-queue known pages in incremental crawls`
- [x] 9. `feat(scripts): add content demo and versioning demo`
- [x] 10. `docs: add ADR 0013 and P7 manual tests`

The plan file itself is committed with step 1 (as in P6).

### 1. Replace Site A (before any extractor)
- **`docs/compliance/sites.md`:** a GTA BOOM row (robots.txt quoted, the terms quote, the licence, the rate and limits with
  reasons), a **licence conditions** list, and GTACars moved to a new **Replaced** section ("not ruled out; replaced
  for its weaker compliance story: no terms page"). The licence conditions:
  - every document keeps its source URL and credits GTA BOOM;
  - never store user comments or Q&A;
  - never store images (often Rockstar's);
  - anything exported or published from GTA BOOM text carries CC BY-NC-SA 4.0 with attribution (P11 export).
- **Seed** (`SiteSeed.cs`): remove `gtacars`; add `Site("gtaboom", "GTA BOOM", "https://www.gtaboom.com/",
  ["/vehicles", "/gta-v-vehicles-database-1fbe"], Http, 0.5m, maxDepth: 3, maxPages: 200)`, with seed URL
  `https://www.gtaboom.com/gta-v-vehicles-database-1fbe`. `SiteConfig` takes the seed URLs separately (today the seed
  helper uses the base URL), so `SiteSeed.Site(...)` gets an optional `seedUrls` argument.
  - **Why these limits:** database page *N* sits at depth *N − 1* and its 48 vehicles one level deeper. Depth 3 fetches
    database pages 1–4 and the vehicles of pages 1–3: **144 vehicle documents** (≥ 100). Page 4's vehicles would be
    depth 4, so they aren't followed. Total ≈ 144 + 4 listings + ≤ 4 `?view=list` variants + `/vehicles/racing-analytics`
    ≈ 155 requests, about 5–6 min at 0.5 req/s. `maxPages: 200` leaves headroom without letting a layout change run away.
  - `gta5mods`: `max_depth` 2 → **1** for P7 (drift #7).
- **Migration `UpdateSiteSeedsForContentPipeline`:** delete `gtacars` (EF `DeleteData`; RESTRICT makes it fail loudly if
  any job referenced it; none exist), insert `gtaboom`, update `gta5mods.max_depth`.
- **Rename** `GtaCarsFields` → `GtaBoomFields` (`SiteKey = "gtaboom"`; fields in the JSON example below); update
  `SiteFieldsJsonConverter`, `DocumentKind.Vehicle`'s comment and the tests. The robots fixture `gtacars.txt` is replaced by
  `gtaboom.txt` (captured 2026-11-29), and `RobotsTxtTests` checks `/account` disallowed, `/api/cheats/x` allowed
  (longest match), and `/vehicles/adder-80bd` allowed.
- **CLAUDE.md** site table, **README** target sites, ADR note (ADR 0013, step 10), `ModelTests.Real_sites_stay_polite`
  (`gtaboom` replaces `gtacars`).

### 2. Domain
- `DocumentVersion.VersionNumber` (int, ≥ 1, set by the store: per document, `max + 1`).
- `DocumentRejection` (new entity): `Id`, `CrawlTaskId` (unique), `PageId`, `SiteId`, `Url`, `Reasons` (`string[]`),
  `Title?`, `RejectedAt`. A rejected candidate is stored with its reasons; nothing else about it is kept.
- `TestSiteFields` (`SiteKey = "testsite"`, no fields): the editable pages are versioned like any document, so the
  versioning demo runs end to end.
- `Document.LastProcessedAt` (newest fetch wins; see step 7).
- `DocumentKind.Page` for TestSite documents.
- GTA5-Mods' `datePublished` also fills the shared `PublishedAt` column, so every site's documents can be sorted by date.

### 3. Application (ports and pipeline)
New in `src/Scraper.Application/Content/`:
```csharp
IHtmlCleaner          IReadOnlyList<Block> ToBlocks(string html, string? rootSelector = null)
IContentExtractor     string SiteId { get; }
                      ExtractionResult Extract(string html, NormalizedUrl url)   // pure; no I/O
IDocumentValidator    ValidationResult Validate(DocumentCandidate candidate)
```
- `ExtractionResult`: `NotADocument` (listing and tool pages) | `Extracted(DocumentCandidate, Metrics?)` | `Failed(reason)`.
- `DocumentCandidate`: `SiteId`, `Url`, `Kind`, `Title`, `VehicleName?`, `PublishedAt?`, `SiteFields`, `Blocks`,
  `CapturedAt`, and `Content` (the `DocumentContent`, so the hash is computed once).
- `DocumentValidator` (rules, pure). **Required:** URL, site, title (non-blank, ≤ 300 chars), ≥ 1 block, content hash
  (64 hex), crawl time, and per site:
  - `gtaboom`: vehicle name, manufacturer, class, ≥ 1 table block;
  - `gta5mods`: author, `datePublished`;
  - `testsite`: none.

  The document ID, version ID and version number are assigned at write time, and the schema guarantees them (PK,
  `NOT NULL`, unique); the store tests assert that they're set.
- **`ProcessCrawlTask`:** after a `Fetched` 2xx HTML response: pick the extractor by `site.Id` → `Extract` (exceptions
  are caught and become `Failed("extractor error: …")`, so a parser bug never dead-letters a fetch) → validate →
  `TaskCompletion.Content` (`None` | `Document(candidate, metrics)` | `Rejected(reasons, title?)`). A **304, a 404/410,
  a redirect or a non-HTML body** carries `None`. A site with no extractor (e.g. `newswire`, `testsite-bench`) carries `None`.
- `ICrawlStore.CompleteTaskAsync` writes the content in the same transaction (step 7).

### 4. `AngleSharpHtmlCleaner` (Infrastructure)
- **Removes:** `script, style, noscript, template, svg, iframe, object, img, picture, figure, video, audio, source, nav,
  header, footer, aside, form, button, input, select`, `[role=navigation|banner|contentinfo|complementary|dialog]`,
  `[aria-hidden=true]`, `.sr-only`, and anything whose `id`/`class` token matches cookie / consent / gdpr / advert / ads /
  sponsor / promo / newsletter / share / social / comment(s) / reply / q-and-a / qa (whole tokens; a word list, not a regex).
- **Walks the root in document order and emits:**
  - `h1–h6` → `Heading`;
  - `p` → `Paragraph`;
  - `ul`/`ol` → `List` (direct `li` text; nested lists flattened in order);
  - `pre`, and `code` outside `p` → `Code` (language from `class="language-x"`);
  - `table` → `TableBlock` (`caption`, the `th` row as header, `td` rows; `colspan` repeats the cell);
  - `dl` → `TableBlock` (header `Spec`/`Value`, one row per `dt`/`dd`; caption = the nearest preceding heading or label);
  - a bare text run inside a `div`/`span`/`section`, split on `<br><br>` → `Paragraph`.
- **Text:** `TextContent`, whitespace collapsed, entities decoded, empty blocks dropped, exact duplicate consecutive blocks dropped.
- **Pure function:** the same HTML always gives the same blocks (a requirement for stable hashes).

### 5. `GtaBoomExtractor`
- **Document pages:** `^/vehicles/[a-z0-9-]+-[0-9a-f]{4}$`. Database pages and `/vehicles/racing-analytics` → `NotADocument`.
- **Root:** `main`. Blocks come from the cleaner with root `main`, **cut at the first `h2` whose text is "Tools"** (the
  tool widgets and site sections that follow aren't content).
- **Fields:**

| Field | Selector / rule | Adder |
|---|---|---|
| Title / vehicle name | `h1#vehicle-detail-heading` | Truffade Adder |
| Manufacturer, class, vehicle type, drive train, seats | the `dd` after the `dt` with that label, in the "Technical Specifications" `dl` | Truffade, Super, Car, AWD, 2 |
| Online price | the `p` before the `p` whose text is "Online price" → digits | 1000000 |
| Top speed (km/h), lap time | "Tested Performance" `dl`: `km/h` number; `m:ss.fff` | 203.2, 00:01:04.365 |
| Release | the `★ …` badge span (e.g. "BASE GAME") | BASE GAME |

- **Never stored:** images (the cleaner removes them), comments/Q&A (none on the page today, and the cleaner rule if they
  appear), the "Compare this vehicle" and "Tools" widgets.

### 6. `Gta5ModsExtractor`
- **Document pages:** `^/vehicles/[a-z0-9-]+$`, excluding the listing/sort/tag shapes (`/vehicles/\d+`,
  `latest-uploads|most-downloaded|most-liked|highest-rated|day|week|month`, `/vehicles/tags/…`) → `NotADocument`.
- **Fields:**
  - title from JSON-LD `name` (fallback: `h1` text without `span.version`);
  - version from `h1 > span.version`;
  - author from JSON-LD `author` (a **credit** field only; no profile is crawled);
  - `UploadedAt` / `LastUpdatedAt` from JSON-LD `datePublished` / `dateModified`;
  - tags from `#tag-list .label`;
  - `VehicleName` = the title with `[…]` / `(…)` groups and trailing version tokens removed
    ("Übermacht Oracle II XS"), a candidate join key that Phase 2 matches.
- **Metrics** (outside the hash): `span.num-downloads`, `span.num-likes` (commas stripped) → `MetricsSnapshot`.
  "Last Downloaded", the rating and the comment count are volatile and not stored.
- **Blocks:** **only** `.file-description .description-body` (the "Show Full Description" button removed), so comments
  (`#comments_tab`), download buttons and the version list never reach a block. The description is the author's text:
  stored for the project with source URL and author credit (`sites.md`), never republished.

### 7. Storage (`PostgresCrawlStore`, same transaction as the page, fetch and children)
- **Document:**
  1. `INSERT INTO documents … ON CONFLICT (page_id) DO NOTHING`;
  2. `SELECT … FOR UPDATE` on that row: it serializes two tasks that processed the same page;
  3. if `completion.At < documents.last_processed_at`, an older fetch lost the race: write nothing else.
- **Version:** `INSERT INTO document_versions (…, version_number) SELECT …, COALESCE(MAX(version_number), 0) + 1 …
  ON CONFLICT (document_id, content_hash) DO NOTHING RETURNING id`.
  - **Inserted:** insert its blocks (`content_blocks`, unique `(version, ordinal)`).
  - **Not inserted** (unchanged content, or a revert A → B → A): look up the existing version by hash.
  - Then `UPDATE documents SET current_version_id = …, last_processed_at = completion.At`.
- **Metrics:** `INSERT INTO metrics_snapshots … ON CONFLICT (crawl_task_id) DO NOTHING`.
- **Rejection:** `INSERT INTO document_rejections … ON CONFLICT (crawl_task_id) DO NOTHING`.
- **Re-running the same message** leaves the same rows: the fetch is `ON CONFLICT` per task, the version per hash, the
  metrics and rejection per task.
- **Migration `AddContentProcessing`:**
  - `document_versions.version_number int NOT NULL` + unique `(document_id, version_number)`;
  - `documents.last_processed_at timestamptz NULL`;
  - table `document_rejections`: FKs to pages, crawl_tasks and sites, all RESTRICT; unique `crawl_task_id`;
    index `(site_id, rejected_at)`.

### 8. Incremental crawls re-queue known pages
- **`StartCrawl` (mode `Incremental`):** the seeds at depth 0, **plus every known page of the site**
  (`pages.site_id = …`, including removed pages so they can come back), up to `MaxPages`, at **depth = `MaxDepth`**.
  Known pages are revalidated with `If-None-Match` / `If-Modified-Since` and aren't expanded; new pages are still found
  through the seeds.
- **Outcomes:** a page that disappeared answers 404/410 → `pages.removed_at` (P5's upsert). A later 200 clears it. A 304
  writes the fetch and no content.
- **New port method:** `ICrawlStore.GetKnownPageUrlsAsync(siteId, limit)`.
- **Full vs incremental** (README and ADR 0013):
  - **full** = seeds only, follow links, no validators;
  - **incremental** = seeds plus every known page, conditional GETs; only an incremental crawl can notice that a page disappeared.

### 9. Demos (scripts, each prints PASS/FAIL)
- **`scripts/demo-versioning.sh` (TestSite, quick):**
  1. full crawl of `/editable/<k>` → document with version 1;
  2. `POST /editable/<k>` new text → incremental crawl → **version 2**, version 1 kept;
  3. incremental crawl again → 304, still 2 versions;
  4. the content isn't changed, but a mock metric would be: covered by tests (TestSite has no counters).
- **Removed page:** TestSite gets `DELETE /editable/{id}` (the next GET answers 410). After the deletion, an incremental
  crawl → `removed_at` set; `POST` the page back → next incremental crawl → `removed_at` cleared, document kept.
- **`scripts/demo-content.sh` (live sites, manual, ~10 min):** a GTA BOOM crawl (≥ 100 valid vehicle documents, 0 rows
  with images or comments) and a GTA5-Mods crawl with seeds `/vehicles`, `/vehicles/2` (≈ 40 mod documents, metrics
  snapshots); prints document, version and rejection counts and the rejection reasons. Not run in CI (it hits live sites).

### 10. Docs
- **New ADR 0013 "Content processing pipeline"** (decisions below, plus the incremental re-queue and the GTA BOOM switch).
- **README:** intro (P7); Target sites (GTA BOOM); Manual testing:
  - documents, versions and rejections queries;
  - the two demos;
  - "rejection reasons" SQL: `select r.reason, count(*) from document_rejections, unnest(reasons) r(reason) group by 1 order by 2 desc`;
  - full vs incremental.
- **CHANGELOG:** one entry per commit.
- **`docs/plans/README.md`:** P7 🔄 → ✅ with a link; the P8 row names Plebmasters Forge.
- **CLAUDE.md:** site table, layout (`Content/` in Application and Infrastructure, `document_rejections`, `scripts/demo-*`), ADRs 0001–0013.

## Block model (one JSON example per site; shown as the store writes it)
```json
{ "site": "gtaboom", "url": "https://www.gtaboom.com/vehicles/adder-80bd", "kind": "Vehicle",
  "title": "Truffade Adder", "vehicleName": "Truffade Adder", "versionNumber": 1,
  "siteFields": { "site": "gtaboom", "manufacturer": "Truffade", "vehicleClass": "Super", "vehicleType": "Car",
                  "priceGtaDollars": 1000000, "topSpeedKmh": 203.2, "lapTime": "00:01:04.3650000",
                  "seats": 2, "driveTrain": "AWD", "release": "BASE GAME" },
  "blocks": [
    { "ordinal": 0, "kind": "Heading", "level": 1, "text": "Truffade Adder" },
    { "ordinal": 1, "kind": "Heading", "level": 2, "text": "Buy" },
    { "ordinal": 2, "kind": "Table", "caption": "Buy", "header": ["Spec", "Value"],
      "rows": [["Step 1", "Buy Adder"], ["Purchase from Legendary Motorsport", "$1,000,000"]] },
    { "ordinal": 3, "kind": "Heading", "level": 2, "text": "Performance & Matchups" },
    { "ordinal": 4, "kind": "Table", "caption": "Tested Performance", "header": ["Spec", "Value"],
      "rows": [["Tested Top Speed", "126.3 mph / 203.2 km/h"], ["Tested Lap Time", "1:04.365"],
               ["Tested Class Rank", "# 57 of 57 in Supers"], ["Tested Overall Rank", "# 160 of 768"]] },
    { "ordinal": 5, "kind": "Heading", "level": 2, "text": "Technical Specifications" },
    { "ordinal": 6, "kind": "Table", "caption": "Technical Specifications", "header": ["Spec", "Value"],
      "rows": [["Vehicle Type", "Car"], ["Manufacturer", "Truffade"], ["Vehicle Class", "Super"], ["Seats", "2 seats"],
               ["Mass", "1,800 kg"], ["Drive Train", "AWD"], ["Gears", "6 gears"]] }
  ] }
```
```json
{ "site": "gta5mods", "url": "https://www.gta5-mods.com/vehicles/ubermacht-oracle-ii-xs-add-on-animated-legacy", "kind": "Mod",
  "title": "Übermacht Oracle II XS [Add-On | Animated | Legacy]", "vehicleName": "Übermacht Oracle II XS",
  "publishedAt": "2026-11-22T11:37:22Z", "versionNumber": 1,
  "siteFields": { "site": "gta5mods", "author": "BD_One", "modVersion": "2.0",
                  "tags": ["Add-On", "Car", "Lore Friendly", "Vanilla Edit"],
                  "uploadedAt": "2026-11-22T11:37:22Z", "lastUpdatedAt": "2026-11-28T16:01:34Z" },
  "blocks": [
    { "ordinal": 0, "kind": "Paragraph", "text": "The Ubermacht Oracle II XS is for those who demand executive comfort …" },
    { "ordinal": 1, "kind": "Paragraph", "text": "Because sometimes the standard Oracle just isn't enough." },
    { "ordinal": 2, "kind": "Paragraph", "text": "Update 2.0: - Added missing B-pillars. - Added new 3D vehicle badges. …" }
  ],
  "metrics (separate row, not hashed)": { "downloads": 964, "likes": 22 } }
```
```json
{ "site": "testsite", "url": "http://testsite:8080/editable/demo", "kind": "Page", "title": "Editable demo",
  "versionNumber": 2, "siteFields": { "site": "testsite" },
  "blocks": [ { "ordinal": 0, "kind": "Heading", "level": 1, "text": "Editable demo" },
              { "ordinal": 1, "kind": "Paragraph", "text": "Changed content." },
              { "ordinal": 2, "kind": "Paragraph", "text": "Version 2." } ] }
```
Images, comments, download links and "Tools" widgets never appear in any block.

## Decisions (each with one rejected alternative; recorded in new ADR 0013)
| # | Decision | Rejected alternative |
|---|---|---|
| 1 | **Process inside the completion transaction.** Extraction is pure CPU work on the body already in memory; its rows commit with the page and fetch, before the ack. One crash rule: a redelivered task redoes everything and the natural keys make it a no-op | **A separate "process" queue/consumer reading `page_fetches`:** a second topology, a window where a page has a fetch but no document, and its own outbox/idempotency story, with no throughput gain (the rate limit, not CPU, is the bottleneck) |
| 2 | **Extractor errors become rejections**, and the task still succeeds | Letting the exception propagate: a parser bug would reject the message and dead-letter a perfectly good fetch |
| 3 | **Extractors are per-site classes with CSS selectors; the cleaner is shared and generic** | One generic "readability" heuristic for every site: the fields (price, class, author) need site knowledge, and heuristic output is hard to test |
| 4 | **`<dl>` label/value lists become `TableBlock`s** (`Spec`/`Value`) | Storing specs only as site fields: Phase 2 would lose the less important rows (mass, gears, coefficients) and the "tables" content type |
| 5 | **Rejections are a table** (`document_rejections`, reasons `text[]`, one row per task) | Logging them only: the reasons couldn't be queried or counted, which is the selector-breakage alarm (Risks) |
| 6 | **Version numbers assigned per document, `max + 1` under a row lock**; a revert points `current_version_id` back to the old version | A global sequence (gaps, and meaningless per document), or a new row on revert (contradicts the `(document, hash)` key, ADR 0010) |
| 7 | **Newest fetch wins** (`documents.last_processed_at`), like `pages` | Last writer wins: an old fetch committing late would roll the current version back |
| 8 | **Incremental re-queues known pages at depth = `MaxDepth`** (revalidate, don't expand) | Known pages at depth 0: every incremental crawl becomes a full crawl from every page |
| 9 | **Source URL via `documents.page_id → pages.url`; licence per site in `sites.md`, emitted by the P11 export** | A denormalized `source_url` column on each version: a second copy of the same fact |
| 10 | **GTA5-Mods: no "replaces" field** (not on the page); the `Replace`/`Add-On` tags are kept | Guessing the replaced vehicle from free text: rule-based guessing is unreliable and unverifiable |

## Files touched
- **Domain:**
  - `Content/{GtaBoomFields (renamed from GtaCarsFields), TestSiteFields, DocumentRejection, DocumentVersion, Document, DocumentKind}.cs`
  - `Sites/SiteConfig.cs` (seed URLs, if needed)
- **Application:**
  - `Content/{IHtmlCleaner, IContentExtractor, IDocumentValidator, DocumentValidator, DocumentCandidate, ExtractionResult, ValidationResult}.cs`
  - `Crawling/{ProcessCrawlTask, ICrawlStore, StartCrawl}.cs`
- **Infrastructure:**
  - `Content/{AngleSharpHtmlCleaner, GtaBoomExtractor, Gta5ModsExtractor, TestSiteExtractor}.cs`
  - `Crawling/CrawlerServiceCollectionExtensions.cs` (registration)
  - `Persistence/Stores/PostgresCrawlStore.cs`
  - `Persistence/Configurations/{SiteSeed, DocumentVersionConfiguration, DocumentConfiguration, DocumentRejectionConfiguration}.cs`
  - `Persistence/Converters/SiteFieldsJsonConverter.cs`
  - `ScraperDbContext.cs`
  - migrations `UpdateSiteSeedsForContentPipeline`, `AddContentProcessing`
- **TestSite:** `DELETE /editable/{id}` (→ 410).
- **Scripts:** `scripts/demo-versioning.sh`, `scripts/demo-content.sh`, `lib.sh` (crawl mode argument).
- **Tests:**
  - `tests/Scraper.Infrastructure.Tests/Fixtures/{gtaboom,gta5mods}/*.html` + `Fixtures/README.md` (source URL, capture date and command for each file; the files are byte-for-byte `curl -A "$CRAWLER_USER_AGENT"` responses)
  - `AngleSharpHtmlCleanerTests`, `GtaBoomExtractorTests`, `Gta5ModsExtractorTests`, `RawResponseTests`, `PostgresContentStoreTests`
  - `tests/Scraper.Application.Tests/{DocumentValidatorTests, ProcessCrawlTaskContentTests, StartCrawlIncrementalTests}.cs`
  - `tests/Scraper.Domain.Tests/{DocumentContentHashTests (rename), DocumentVersionTests}.cs`
  - `Fixtures/robots/gtaboom.txt`
- **Docs:**
  - `docs/decisions/0013-content-processing-pipeline.md`, `docs/compliance/sites.md`, `docs/plans/README.md`
  - `CLAUDE.md`, `README.md`, `docs/CHANGELOG.md`, this plan
- **No new settings.**

## Fixtures (captured once in step 5/6, never fetched by tests)
- **GTA BOOM:** `vehicle-adder.html`, a second vehicle of another type (e.g. an aircraft: different spec rows) and
  `database-page-1.html`.
- **GTA5-Mods:** `listing-page-1.html`, `mod-oracle.html`, and a mod tagged `Replace`.
- **Synthetic copies** for change detection: `mod-oracle-counts-changed.html` (only the downloads/likes numbers edited)
  and `mod-oracle-description-changed.html` (one description sentence edited).
- About 8 requests in total, at least 3 s apart, with our User-Agent.

## Tests
- **Cleaner (`AngleSharpHtmlCleanerTests`, inline HTML):**
  - scripts, styles, nav, footer, cookie banner, ad, comment section and images are removed;
  - each block type is produced, in order;
  - `dl` → `TableBlock`; `table` with `th` / `colspan`;
  - `<br><br>` → paragraphs; whitespace and entities normalized;
  - the same input gives the same blocks;
  - an empty root gives no blocks.
- **Extractors (fixtures):**
  - every field in the tables above equals the expected value;
  - listing, tool and tag pages → `NotADocument`;
  - no block contains comment text, a `/download/` link text, or an image URL;
  - the GTA BOOM blocks stop before "Tools".
- **Static check (`RawResponseTests`):** for each extractor fixture, every extracted scalar field (and every table cell)
  appears as text in the **raw** response (HTML-entity-decoded, whitespace-normalized). No browser is involved anywhere,
  which is the evidence that Sites A and C are static.
- **Validator (`DocumentValidatorTests`):** each required field missing → its reason; per-site required fields; a valid
  candidate → valid; several problems → several reasons.
- **Change detection (domain and unit):**
  - `mod-oracle-counts-changed.html` → **same hash**, different metrics ("a changed download count does NOT create a version");
  - a changed description → a new hash;
  - a GTA BOOM price change → a new hash;
  - reordered whitespace → the same hash.
- **Pipeline (`ProcessCrawlTaskContentTests`, fakes):**
  - 200 → `Document` content in the completion;
  - 304 / 404 / redirect / non-HTML → `None`;
  - extractor throws → `Rejected("extractor error…")`, task acked;
  - invalid → `Rejected(reasons)`;
  - a site without an extractor → `None`.
- **Store (`PostgresContentStoreTests`, `[PostgresFact]`):**
  - the same completion twice → 1 document, 1 version, 1 metrics row (idempotent);
  - changed content → version 2, version 1 kept, `current_version_id` → 2;
  - counts only changed → still 1 version, 2 metrics snapshots;
  - revert A → B → A → 2 versions, current → version 1;
  - an older fetch committing after a newer one doesn't move `current_version_id`;
  - a rejection is stored once and its reasons can be queried;
  - blocks are stored in order with their types; ID, version number and capture time are set.
- **Incremental (`StartCrawlIncrementalTests`, store test):**
  - known pages are enqueued at depth `MaxDepth` with the seeds at 0;
  - removed pages are included;
  - capped at `MaxPages`;
  - a full crawl enqueues seeds only.
- **TestSite versioning (E2E, `demo-versioning.sh`):** v1 → POST → v2 (v1 kept) → 304 → still v2 → DELETE → removed →
  POST → restored.
- **Model and architecture:** `HasPendingModelChanges` false; the new unique keys; RESTRICT on the new FKs; Application
  still free of AngleSharp/Npgsql.

## Manual demo (README, recorded in Changes)
```bash
docker compose up --build -d && docker compose up -d --scale worker=2
scripts/demo-versioning.sh                       # PASS: v1 → v2, 304 keeps v2, 410 → removed, 200 → restored
curl -X POST localhost:8080/crawls -H 'content-type: application/json' -d '{"siteId":"gtaboom"}'
curl -X POST localhost:8080/crawls -H 'content-type: application/json' \
     -d '{"siteId":"gta5mods","seeds":["https://www.gta5-mods.com/vehicles","https://www.gta5-mods.com/vehicles/2"]}'
```
```sql
select s.id, count(distinct d.id) docs, count(v.id) versions
from sites s join pages p on p.site_id = s.id join documents d on d.page_id = p.id
join document_versions v on v.document_id = d.id group by s.id;          -- gtaboom ≥ 100, gta5mods ≈ 40
select r.reason, count(*) from document_rejections, unnest(reasons) r(reason) group by 1;   -- expected: none or few
select v.title, b.ordinal, b.kind, b.caption from document_versions v join content_blocks b on b.document_version_id = v.id
where v.vehicle_name = 'Truffade Adder' order by b.ordinal;            -- the block model above
select downloads, likes, captured_at from metrics_snapshots order by captured_at desc limit 5;
```

## Done criteria
- GTA BOOM replaces GTACars (seed, fields, docs, `sites.md` with the licence conditions); GTACars is listed under "Replaced".
- A GTA BOOM crawl yields **≥ 100 valid vehicle documents**; a GTA5-Mods crawl of listing pages 1–2 yields valid mod
  documents with metrics snapshots. Rejections are 0 or explained, and their reasons can be queried.
- No stored block contains comment text or an image URL (checked by SQL in the demo and by tests).
- `demo-versioning.sh` PASS (v2 created, v1 kept, 304 adds nothing, removed and restored).
- All tests pass locally with the integration variables set, and in CI. The static check passes for both sites. Format
  check and Release build are clean; architecture tests are green.
- ADR 0013 is written. README Manual testing, CHANGELOG, CLAUDE.md, `docs/plans/README.md` and `sites.md` are updated.
- Brief Task 1.5: the cleaner and change-detection unit tests exist and pass.

## Risks
- **Fragile selectors** (GTA BOOM uses utility CSS classes; Next.js markup can change on a redeploy). Mitigations:
  - anchor on ids, headings and label text (`#vehicle-detail-heading`, the `dt` label, "Online price"), never on Tailwind classes;
  - prefer JSON-LD where it exists (GTA5-Mods).
  
  **How breakage shows up:** the validator rejects the candidate ("missing manufacturer", "no table block") and the
  `document_rejections` reason counts jump, instead of silently storing empty documents. The demo and README show the
  query, and P10's dashboard will show the counts.
- **Hash churn after a cleaner change:** any rule change creates one new version per page. Keep the cleaner rules
  versioned in ADR 0013 and the change detection tests.
- **Large pages** (GTA BOOM 535 KB, mostly inline SVG and the streaming payload): parse time is fine, but raw HTML is kept
  in `page_fetches` (TOAST compresses it); retention stays out of scope.
- **GTA5-Mods descriptions are authors' text:** stored for the project with credit, never republished (P11 exports
  factual fields and links only).
- **Live demo depends on the sites:** tests never do; the demo script reports rather than fails CI.
- **Incremental crawls of big sites** re-queue up to `MaxPages` known pages at the site's rate (gtaboom ≈ 5 min, fine).

## Changes
- **2026-11-29: plan saved.** The `save-plan` skill wasn't available in the session, so the approved plan was written to
  this file directly (as for P6), with `Approval: approved in plan mode (2026-11-29)`.
- **2026-11-29: step 1, GTA BOOM replaces GTACars.**
  - `SiteConfig` already accepted separate seed URLs; only the `SiteSeed.Site` helper hard-coded the base URL, so it got an
    optional `seedUrls` argument (no Domain change).
  - `GtaBoomFields` has the fields from the plan's JSON example (manufacturer, class, type, price, top speed, lap time,
    seats, drive train, release). Seats is hashed through the existing `long?` formatter.
  - The robots.txt fixture was captured with one request (our User-Agent) and matches the live file read during planning.
    The old multi-agent-group test went with the GTACars fixture; the Rockstar fixture still covers that RFC case.
  - Left as they are: `gtacars.net` in URL-logic tests (`NormalizedUrlTests`, `SiteScopeTests`,
    `AngleSharpLinkExtractorTests`, `RedisSeenUrlStoreTests`, `StartCrawlTests`). Those are example URLs for URL handling,
    not Site A. ADR 0010 keeps its text; ADR 0013 (step 10) records the rename.
  - README's SQL examples (steps 3–5) inserted rows for `'gtacars'`, which the foreign key would now reject; they use
    `'gtaboom'`.
  - New model test `Gtaboom_replaces_gtacars_and_is_seeded_from_the_vehicles_database` (seed URL, prefixes, limits,
    `gta5mods` depth 1, no `gtacars` row).
  - Verified: Release build and format clean; `dotnet test` 304 passed, 0 skipped (integration variables set); the migrator
    applied `UpdateSiteSeedsForContentPipeline` to the Compose database, and `sites` shows `gtaboom` (0.5 req/s, depth 3,
    200 pages, seed = the database page) and `gta5mods` at depth 1.
- **2026-11-29: step 2, the migration moved here from step 7.**
  - The new entity members change the EF model, and `ModelTests.Migrations_match_the_model` fails without a migration,
    so **`AddContentProcessing`** (planned in step 7) is part of this commit, together with the EF mapping
    (`DocumentRejectionConfiguration`, the `(document_id, version_number)` unique index, the `DbSet`, `TestSiteFields` in the
    jsonb converter). Step 7 now only writes the store code.
  - EF adds `version_number` with `DEFAULT 0` to fill existing rows (there are none). The migration then drops the
    default, so an insert that forgets the number fails instead of creating "version 0". README's manual SQL example
    (step 4) now inserts `version_number = 1`, and step 2 counts 12 tables.
  - The "newest fetch wins" rule lives in the domain too: `Document.SetCurrentVersion(version, fetchedAt)` ignores an
    older fetch, and `IsNewerOrSame` lets the store check before writing. The store still takes the row lock (step 7).
  - `DocumentVersion.Create` takes the version number (≥ 1); the store computes it under the lock and then builds the
    entity, so the invariant stays in the domain.
  - The GTA5-Mods `datePublished` → `PublishedAt` mapping in the plan's step 2 is extractor work and happens in step 6.
  - Verified: `dotnet test` 318 passed, 0 skipped; the migrator applied `AddContentProcessing`; `\d document_rejections`
    shows the unique `crawl_task_id`, the `(site_id, rejected_at)` index and three RESTRICT foreign keys; `version_number`
    is `NOT NULL` with no default.
- **2026-11-29: step 3, candidate and validation shapes.**
  - `DocumentCandidate` carries nullable fields (the domain's `DocumentContent` refuses a blank title, so a candidate
    can't be one). The validator builds the `DocumentContent` and its hash only for a valid candidate and returns them as
    a `ValidDocument`; that's where "content hash present" is guaranteed. Metrics travel on the candidate
    (`ContentMetrics`) and are never part of the hash.
  - `CapturedAt` is the **fetch time**, taken once right after the fetch and also used as the completion's `At`, so the
    version's capture time and the "newest fetch wins" comparison use the same clock reading.
  - `TaskCompletion.Content` is an optional last parameter (null = none), so existing callers and store tests are
    unchanged. `PostgresCrawlStore` doesn't write content yet: storing documents, versions, metrics and rejections is
    step 7. Until then a crawl behaves exactly as before.
  - No content extractors are registered yet (the `IEnumerable<IContentExtractor>` is empty); `DocumentValidator` is
    registered in `AddCrawler()`.
  - Verified: Release build and format clean; `dotnet test` 336 passed, 0 skipped (18 new Application tests).
- **2026-11-29: step 4, cleaner details.**
  - Besides the port's `ToBlocks(html, rootSelector)`, the cleaner has `ToBlocks(IElement)` (Infrastructure only), so an
    extractor parses the page once, reads its fields, then hands the content root over. The root is cloned, so the
    extractor's document is never changed.
  - Only `pre` becomes a code block; an inline `code` stays part of its paragraph's text (the plan's "`code` outside `p`"
    would split sentences such as "set `topSpeed` to 160" into three blocks).
  - A `dl`'s caption is the short label (≤ 80 characters) right before it, otherwise the last heading: GTA BOOM puts
    "Tested Performance" in a `p` before its `dl`, and the other lists directly under an `h2`.
  - `<br>` is kept as a marker character while text is collected, so source-code newlines stay plain whitespace while
    `<br><br>` still separates paragraphs (GTA5-Mods descriptions are `<br>`-separated text in a `span`).
  - Noise words are matched against whole id/class words split on spaces, `-` and `_` ("cookie-banner" → "cookie"), not
    as substrings, so Tailwind classes such as `shadow-md` or `border` never match.
  - Verified: 13 cleaner tests; full suite 349 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 5, GTA BOOM extractor and what the fixtures taught.**
  - Fixtures (3 requests, 3 s apart, our User-Agent, all 200): `vehicle-adder.html`, `vehicle-akula.html` (a helicopter,
    instead of "an aircraft") and `database-page-1.html`, 1.85 MB in total. The test project copies `Fixtures/**` to its
    output.
  - **The manufacturer is not required.** The Akula shows "Manufacturer: -". Requiring it (plan step 3) would reject most
    aircraft, so `DocumentValidator` now requires only vehicle name, class and a table block for GTA BOOM; "-", "N/A" and
    similar placeholders are read as missing.
  - **Cleaner fixes found on the real page** (each with a cleaner test):
    - the lap-time label contains a hidden tooltip, so `[role=tooltip]` is removed;
    - the "Buy" section is an `ol` whose items hold `dl`s, which had become one jammed list item ("Step 1Buy Adder…"):
      such lists are now walked as sections;
    - `TextContent` glues neighbouring block elements, so headings, items, cells and labels use `TextOf`, which inserts
      a space at block boundaries;
    - the coefficients `dl` sits in `<details><summary>Advanced Stats</summary><p>description.</p><dl>`: captions skip
      sentences ending in "." and accept `summary`/`legend`/`label`.
  - Blocks keep page order, so the release badge and the class label come **before** the `h1` (as on the page). The
    plan's JSON example started at the heading; the real order is "★ BASE GAME", "Super", heading, price, "Buy" …
  - The static check lives in `GtaBoomExtractorTests.Every_extracted_value_is_in_the_raw_response` (a theory per fixture)
    with a shared helper (`FixtureFiles.AssertInRawMarkup`) instead of a separate `RawResponseTests` class. It removes
    `<script>` contents first, so a value only passes if it is in the HTML markup, not merely in Next.js's embedded data.
  - Verified: 11 extractor tests + 4 new cleaner tests; full suite 364 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 6, GTA5-Mods extractor.**
  - Fixtures (3 requests, 3 s apart, all 200, no challenge): `listing-page-1.html`, `mod-oracle.html` and
    `mod-stanier-remake.html`. No mod on listing page 1 carries a "Replace" tag, so the third fixture is a mod **without**
    the "Add-On" tag (the usual sign of a replacement); it confirms there's no "replaces" field to read.
  - Between the planning check and the capture the Oracle's downloads went from 964 to 969: real proof that counters move
    on their own and must stay out of the hash.
  - The page repeats its tags, description and version list for the mobile layout, so the extractor takes the first
    description, de-duplicates tags, and reads the counters only inside `.file-stats` (the version rows reuse the
    `num-downloads` class). Slugs may contain `_` (`gta-vi-grotti_vi`).
  - The dates come from JSON-LD (inside a `<script type="application/ld+json">`). The static check gained
    `AssertInRawResponse` for them: JSON-LD is plain data in the response and needs no JavaScript, but it isn't markup.
    Every other value is checked with scripts removed.
  - The synthetic description fixture edits both copies of the sentence (desktop and mobile).
  - Verified: 14 extractor tests; full suite 378 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 7, storing content.**
  - Versions and blocks are written with raw `INSERT … ON CONFLICT` (ADR 0010's rule), not EF's `Add`: site fields with the
    jsonb converter's options, table header/rows with the same JSON options as the EF mapping, so EF reads them back
    (the block test loads them through EF).
  - The **metrics snapshot is written even when the fetch lost the race**: it's an observation of that task (unique per
    task), and the "newest fetch wins" rule is about the current version, not about counters. An older fetch writes no
    version at all (not even a non-current one).
  - Content is written only for `TaskOutcome.Succeeded` with a page row; a removed page (404/410) or a skipped task writes
    none, even if a caller passed content.
  - **Mutation check:** disabling the race guard made exactly `An_older_fetch_committing_after_a_newer_one_does_not_move_the_current_version`
    fail; the guard was restored.
  - Verified: 8 new store tests; full suite 386 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 8, incremental re-queue.**
  - Known pages are filtered by the site's current scope (a page found under an old prefix isn't re-queued) and don't
    duplicate a seed; seeds come first, and the total stays within `MaxPages`. All start tasks are marked seen.
  - Fixed on the way: `StartCrawl` published every start message with depth 0 regardless of the task; it now uses the
    task's depth (otherwise known pages would have been expanded by the worker, which reads the depth from the message).
  - Verified: 3 use-case tests + 1 store test; full suite 390 passed, 0 skipped; format and Release build clean.
- **2026-11-29: step 9, demos, and a third TestSite alias.**
  - **New site `testsite-versions`** (migration `AddVersioningTestSite`, compose alias, `/editable` only, depth 0): an
    incremental crawl re-checks every known page of its site, and `testsite` already knows ~1,260 pages from benchmarks
    and demos (1,000 re-checks at 5 req/s = over 3 minutes per crawl). The demo's site only ever knows editable pages,
    so each incremental crawl takes about a second. Same reasoning as P6's `testsite-bench`: a separate authority gets its
    own row, bucket and known pages with no new code path. `TestSiteFields` are shared by the local test sites
    (`TestSiteFields.IsLocalTestSite`), so the validator accepts them for `testsite-*`.
  - `TestSiteExtractor` (planned in the file list) came with this step; TestSite's `DELETE /editable/{id}` makes the
    next GET answer 410 until a POST brings the page back.
  - **`demo-versioning.sh` PASS in 8 s:** full → v1 "Original content."; POST + incremental → 200, 2 versions, v2 current;
    incremental → 304, still 2; DELETE + incremental → 410, removed, 2 versions kept; POST + incremental → 200, removed
    mark cleared, v3 "Restored content.".
  - **`demo-content.sh` PASS in 542 s (live, 2026-11-29):** GTA BOOM 200 pages crawled, **190 vehicle documents**,
    0 rejections; GTA5-Mods 71 pages, **40 mod documents**, 40 metrics snapshots, 0 rejections; no block contains an image
    URL or a `/download/` link; the Adder has 29 blocks (Super, $1,000,000).
  - **More GTA BOOM vehicles than estimated (190, not 144):** the database's `?view=list` variant (depth 1) lists about
    100 vehicles instead of 48, so depth 2 held 148 vehicles and the 200-page budget ended the crawl before database
    page 3. The budget did its job (bounded at 200 requests, about 7 minutes at 0.5 req/s).
  - README Manual testing step 10 (both demos, queries, full vs incremental) is in this commit, with the step-2 counts
    (6 sites) and the content tables named; CLAUDE.md layout lists the new scripts and aliases.
- **2026-11-29: step 10, docs.**
  - ADR 0013 records the pipeline as built, including what the real pages changed (manufacturer optional, `dl` captions,
    sections inside lists, the third TestSite alias).
  - README Manual testing step 10 went in with step 9 (CLAUDE.md's rule: a testable change updates the manual tests in
    the same commit); this step updates the status line, the "current" plan and the ADR range.
  - The plan index shows P7 in progress (it becomes ✅ in the close-out after the PR is merged, as with P5 and P6) and names
    Plebmasters Forge as P8's Site B candidate, pending its compliance check.
  - The CHANGELOG's P6 close-out line sat under a second "Changed" heading in `Unreleased`; it's merged into the first.
  - Verified: old-label grep from P6 still empty; Release build 0 warnings, format clean; full suite 397 passed, 0 skipped.
- **2026-11-29: closed out.** PR #5 was merged by rebase on 2026-11-29 (`0e93788`; same tree as the branch). The
  CHANGELOG's `Unreleased` items moved to `[P7 · M3] Processing, extraction, validation and versioning: 2026-11-29 (PR #5)`;
  CLAUDE.md ticks P7 and the plan index marks it done.
