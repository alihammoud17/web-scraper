# ADR 0016: Full-text search in PostgreSQL

**Status:** Accepted (2026-12-01, P10)

## Context
The brief asks for `GET /search?q=&site=`: full-text search over the crawled documents, with snippets. The content is
stored as structured blocks (ADR 0010): a version's title is on `document_versions`, its headings, paragraphs, lists,
tables and code are rows in `content_blocks`. For this theme (Jenkins & CI/CD) the code blocks matter as much as the prose:
people search for `withCredentials`, `docker.image` or a Tekton `kind`. Versions are write-once: changed content is a new
version, unchanged content writes nothing (ADR 0009). The data is small (hundreds to a few thousand documents per crawl).

## Decision
- **A stored `tsvector` per version** (`document_versions.search_vector`, nullable, a GIN index
  `ix_document_versions_search_vector`), weighted **title A > headings B > body C**. The body includes paragraphs, list
  items, table caption/header/cells and **code**.
- **One SQL definition**, created by the `AddDocumentSearch` migration: `document_heading_text(id)`,
  `document_body_text(id, for_index)` and `document_search_vector(id)`. The same function fills new versions and backfills
  old ones, so the two can't drift.
- **How it stays up to date:** a version never changes, so its vector is computed exactly once. `PostgresCrawlStore` runs
  `UPDATE document_versions SET search_vector = document_search_vector(id)` right after inserting the new version's blocks,
  **in the same transaction**: a committed version always has its vector, and the GIN index is maintained by PostgreSQL
  on that write. A new current version only moves `documents.current_version_id`; search joins on it, so nothing is
  recomputed. Removed pages are filtered through `pages.removed_at` at query time. The migration backfilled every
  existing version.
- **Code is tokenized for search:** for the index only, `.`, `/`, `:` and `=` in code become spaces. PostgreSQL's default
  parser reads `docker.image` and `tekton.dev/v1` as single host/file tokens, so a search for `docker` or `tekton` would
  miss them (checked with `to_tsvector` during P10). `'english'` everywhere: one query parse, and stemming (`pipelines` →
  `pipelin`) also applies to identifiers such as `withCredentials`.
- **Querying:** `websearch_to_tsquery('english', q)` (quotes, `or`, `-word`; never a syntax error), current versions of
  pages that aren't removed, optional site. **Ranking:** `ts_rank(search_vector, query, 1)` with the default weights
  (D 0.1, C 0.2, B 0.4, A 1.0); normalization 1 divides by the log of the length, so a long forum thread doesn't win on
  repetition alone. Order `rank DESC, document id`.
- **Snippets:** `ts_headline` over title, headings and body (code as stored), up to two fragments of 10–30 words, run
  **only for the rows of the requested page**. The matches are marked with two control characters; the API HTML-encodes
  the fragment and only then turns the markers into `<mark>`, so a snippet is safe HTML. (`ts_headline`'s parser already
  drops tag-shaped tokens such as `<script>`; the encoding covers every other `<`, `>` and `&`.)
- **No `LIKE '%term%'`** anywhere: a test runs `EXPLAIN` with sequential scans disabled and requires the GIN index.

## Rejected alternatives
- **A trigger on `content_blocks`** that recomputes the vector: it fires once per block row (N recomputes per version), and
  the logic is hidden from the write path. The store already knows the moment a version is complete.
- **Code at weight D:** a Jenkinsfile match would rank below a passing mention in prose, the opposite of what this theme
  needs.
- **The `simple` configuration for code** (no stemming) with a second, parallel query: two parses per search, and plurals
  would miss.
- **An external search engine** (Elasticsearch, OpenSearch, Meilisearch): another container, another copy of the data to
  keep in sync, for a corpus PostgreSQL searches in milliseconds.
- **`<b>` markers straight from `ts_headline`:** scraped text would reach the client unescaped.

## Consequences
- Search costs one GIN lookup plus ranking; snippets are computed for at most one page of hits (≤ 100).
- Positions above 16,383 lose position information, and bodies are capped at 1 M characters (to_tsvector rejects vectors
  over 1 MB). A document past that would fail its task visibly, not silently.
- Snippet highlighting runs over code as stored, so a match that came from a dotted name (`docker.image`) can appear
  without a `<mark>`; the hit itself is still found and ranked.
- Phase 2 (RAG) can use the same structured blocks; the vector is derived data, like concepts, and stays out of the
  content hash.
