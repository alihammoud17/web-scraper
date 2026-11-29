# ADR 0013: Content processing pipeline

**Status:** Accepted (refines ADR 0009 and ADR 0010; P7). *Updated 2026-11-29 (P8, ADR 0014): the GTA extractors described below were replaced by `JenkinsIoExtractor` and `JenkinsCommunityExtractor`; the pipeline, cleaner, validation and versioning are unchanged.*

## Context
Until P7 the crawler stored pages, fetches and links but no content: `documents`, `document_versions`,
`content_blocks` and `metrics_snapshots` existed (ADR 0010) and stayed empty. Every successful fetch now has to become
a validated, structured, versioned document, without breaking P5's guarantees (ADR 0012): ack only after the commit,
at-least-once delivery, idempotent writes. Extraction must use selectors, parsers and rules only (no LLM or AI). Phase 2
needs structured blocks, never flattened text. Site A changed from GTACars.net to GTA BOOM at the same time (licence:
`docs/compliance/sites.md`).

## Decision

### Pipeline
```
fetch (2xx HTML) ─► extractor for the site (CSS selectors, pure) ─► NotADocument │ Failed(reason) │ Candidate
                                                                                      │               │
                                     candidate + fetch time ─► DocumentValidator ─► Invalid(reasons) │ Valid(content, hash)
                                                                                      ▼               ▼
         ONE transaction with the page, fetch, links and child tasks (ADR 0012):  document_rejections   document → row lock →
                                                                                   (one per task)       metrics snapshot →
                                                                                                         version (if new hash) +
                                                                                                         blocks → current version
                                                                                      └──────── commit ─┘ → publish children → ack
```
- **Ports in Application** (`IHtmlCleaner`, `IContentExtractor`, `IDocumentValidator`); AngleSharp implementations in
  Infrastructure. Extractors are pure: they only read the HTML they are given.
- **Only a 2xx HTML body of a site with an extractor is processed.** A 304, 404/410, redirect, non-HTML body or a site
  without an extractor carries no content (a 404/410 still marks the page removed, ADR 0010).

### Cleaner (`AngleSharpHtmlCleaner`)
Removes scripts, styles, navigation, headers, footers, forms and buttons, images and media, hidden, screen-reader-only and
tooltip text, and elements whose id/class **words** name cookie banners, ads, share widgets or comment/Q&A sections. Then it
walks the content root in document order: h1–h6 → heading; p → paragraph; ul/ol → list (nested lists flattened; a list
whose items hold spec lists, tables or headings is walked as sections); pre → code; table → table block; **dl → table
block with header `Spec`/`Value`**, captioned by the short label or heading before it; loose text → paragraphs split at
`<br><br>`. Text is whitespace-collapsed with a space at block boundaries. The same HTML always gives the same blocks.

### Extractors
- **GTA BOOM** (`/vehicles/<name>-<4 hex>`): the heading id and visible labels ("Manufacturer", "Online price", "Tested Lap
  Time"), never utility CSS classes; blocks are `main` cut before the "Tools" section. Database and tool pages have no
  document.
- **GTA5-Mods** (`/vehicles/<slug>`): JSON-LD `CreativeWork` for title, author and dates; `h1 span.version`; tags; the
  download and like counters as **metrics** (never hashed, ADR 0009); blocks are the description only, so comments,
  download buttons and the version list never reach a block. There is no "replaces" field on the page, so none is guessed.
- **TestSite** (`/editable/{id}` on `testsite` and its `testsite-versions` alias): plain pages for the versioning demo.

### Validation
Required: site, URL, title (≤ 300 characters), ≥ 1 block, crawl time, site fields of the page's own site; GTA BOOM also
vehicle name, class and a table block (the manufacturer is optional: most aircraft show "-"); GTA5-Mods an author and a
publish date. A rejected candidate is stored in `document_rejections` with **every** reason.

### Versioning
- The content hash covers title, vehicle name, publish date, site fields and blocks (ADR 0009); metrics, links, raw HTML
  and times never.
- `document_versions` is unique per `(document, hash)`; a new hash gets `version_number = max + 1` under a row lock on the
  document. Unchanged content adds nothing; a revert A → B → A points the document back to version A.
- **Newest fetch wins:** `documents.last_processed_at` stops an older fetch that commits later from moving the current
  version back (the same rule as `pages`). Its metrics snapshot is still recorded: it's that task's observation.

### Full and incremental crawls
- **Full:** the seeds at depth 0, links followed, no validators.
- **Incremental:** the seeds at depth 0 **plus every known page of the site** (removed pages included, in scope, up to
  `MaxPages`) at depth `MaxDepth`, fetched with `If-None-Match` / `If-Modified-Since` and not expanded. A 304 adds a
  fetch and no content; a page that disappeared answers 404/410 and is marked removed; a later 200 clears the mark.
  Only an incremental crawl can notice that a page disappeared.

## Rejected alternatives
| Decision | Rejected alternative |
|---|---|
| Process inside the completion transaction | **A separate "process" queue and consumer reading `page_fetches`:** a second topology, a window in which a page has a fetch but no document, and its own outbox/idempotency story, for no throughput gain (the rate limit, not CPU, is the bottleneck). |
| Extractor errors become rejections; the task succeeds | **Letting the exception propagate:** a parser bug would reject the message and dead-letter a perfectly good fetch. |
| Per-site extractors with CSS selectors, one shared cleaner | **A generic "readability" heuristic for every site:** fields such as price, class or author need site knowledge, and heuristic output is hard to test. |
| `dl` label/value lists as `Spec`/`Value` tables | **Spec values only as site fields:** Phase 2 would lose the less important rows (mass, gears, coefficients) and the "tables" content type. |
| Rejections in a table (reasons `text[]`) | **Logging them only:** the reasons couldn't be counted, and the counts are the selector-breakage alarm. |
| Version numbers per document, max + 1 under a row lock | **A global sequence** (gaps, meaningless per document) or **a new row on revert** (contradicts the `(document, hash)` key). |
| Newest fetch wins | **Last writer wins:** an old fetch committing late would roll the current version back. |
| Incremental: known pages at the depth limit | **Known pages at depth 0:** every incremental crawl would become a full crawl from every known page. |
| Source URL through `documents.page_id → pages.url`; licence per site in `sites.md` | **A `source_url` column on every version:** a second copy of the same fact. |

## Consequences
- A crawl now produces documents, versions, blocks, metrics and rejections in the same commit as the fetch; a redelivered
  message changes nothing (tested against real PostgreSQL).
- **Selector breakage is visible:** a site redesign shows up as a jump in rejection reasons
  (`select r.reason, count(*) from document_rejections, unnest(reasons) r(reason) group by 1`), not as silently empty
  documents.
- Any change to the cleaner or an extractor that changes blocks changes hashes, so the next crawl adds one version per
  page. Such changes should be deliberate and noted in the CHANGELOG.
- The static check (every extracted value is in the raw HTTP response, scripts removed) is the evidence that Sites A and C
  need no browser.
- Raw HTML stays in `page_fetches` (GTA BOOM pages are ~0.5 MB, mostly inline SVG and the Next.js payload); TOAST
  compresses it, and retention is out of scope.
