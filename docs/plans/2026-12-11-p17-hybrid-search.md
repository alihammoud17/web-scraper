# P17: Hybrid retrieval and `GET /search/hybrid`

- **Date:** 2026-12-11
- **Milestone:** M7 RAG core
- **Branches:** `p17-plan` (this plan, docs PR), `p17-query-jobs` (part 1 of 2), `p17-hybrid-search` (part 2 of 2)
- **Goal:** a viewer searches the current chunks with keyword + vector retrieval fused by RRF; the question is embedded
  by a worker over RabbitMQ request-reply (ADR 0020); when no reply comes in time the API answers keyword-only, marked
  as degraded.
- **Status:** done
- **Approval:** approved in plan mode

## Context
P16b embedded every current chunk (`embeddings`, keyed by model + content hash) and gave chunks a `tsvector`
(`chunks.search_vector`, GIN). P17 is the retrieval step P18a's `/ask` builds on. ADR 0020 rules: the API never calls a
model, query-time calls run on a worker as queued jobs with a reply timeout; only `ModelJobs__ReplyTimeoutSeconds`
exists so far (API, default 30 s, unused).

## Delivery: one plan, two PRs (the ~1,000-line limit)
Estimated ~1,750 changed lines without generated files, so: this plan in its own docs PR (as P16a/P16b), then
- **Part 1 of 2, query jobs (~900):** request item 1: query topology, worker consumer, API reply client, query dead
  letters in `/dlq`, tests with a fake worker. Nothing calls it yet (like P15b's plumbing).
- **Part 2 of 2, hybrid search (~800):** items 2–4: fusion, SQL, endpoint, contract, OpenAPI + web types,
  `scraper.http`, tests, docs.

## Design

### 1. Request-reply (part 1)
- **What the worker does:** embeds the question only. It replies `{ model, vector }`; the API runs both SQL searches
  itself (it already owns the read queries, and needs the model name to join `embeddings`, which is worker-only config).
  P18a reuses the same job for `/ask`'s retrieval.
- **Topology:** `new RabbitMqTopology("query")`, keyed `"query"` in `AddCrawlQueue()` (API + worker): `query`,
  `query.tasks` (quorum, delivery limit 5, DLX `query.dlx`), `query.dead`. **No retry tiers:** a delayed retry is
  useless to a caller waiting seconds; a failed query job is dead-lettered at once.
- **Messages (Application/Ai):** `QueryEmbeddingJob(string Text, DateTimeOffset Deadline)`;
  `QueryEmbeddingReply(string? Model, float[]? Vector, string? Error)`. Correlation id and reply-to are AMQP
  properties; message id = correlation id.
- **Port (Application/Ai):** `IQueryEmbedder.EmbedAsync(text, ct) → QueryEmbedding?` (`Model`, `Vector`), null when
  there is no usable reply in time. Implementations: `RabbitMqQueryClient` (Infrastructure) and the API tests' fake.
- **`RabbitMqQueryClient` (API side, singleton):** on first use declares the query topology and one **reply queue per
  API instance**: exclusive, auto-delete, server-named, consumed with auto-ack on its own channel. Pending requests:
  `ConcurrentDictionary<Guid, TaskCompletionSource<QueryEmbeddingReply>>`. Publish (confirmed, via
  `RabbitMqPublisher`) → wait `ReplyTimeoutSeconds` or the request's cancellation → remove the entry. A reply with an
  unknown id (late, after a timeout) is logged and dropped. An error reply completes at once (no waiting out the timeout).
  A broker that is down is the same as a timeout: log, return null.
- **`RabbitMqPublisher`:** `PublishAsync` gains optional `correlationId` and `replyTo` (both used for requests and
  replies; replies go to the default exchange, routing key = reply queue). No new publisher class.
- **Worker: `QueryJobConsumerService`** (third consumer, prefetch 1, its own channel, so it runs beside crawl and index
  jobs): deserialize → **past `Deadline`: ack and drop** (the caller has given up; not a failure) → `EmbedQuery` →
  publish the reply → ack. On failure: publish an error reply (best effort), then nack without requeue, so the broker
  dead-letters it to `query.dead`. A reply that can't be routed (API instance gone) is logged, and the job is acked.
- **`EmbedQuery` (Application/Ai):** one call to the ledger-wrapped `IEmbeddingGenerator` with
  `"search_query: " + text`, checks the vector size against `EmbeddingModel` → one `model_calls` row per question.
  Query vectors are **not cached** (user text, rarely repeated; the cache is for chunk text, ADR 0020).
- **Failed jobs in `/dlq`:** migration `AddQueryDeadLetters`:
  - `kind` gains `Query`; new `query_id uuid NULL` (unique index = natural key, `ON CONFLICT DO NOTHING`) and
    `query_text text NULL`;
  - `site_id` and `url` become nullable (a query has no page); the CHECK becomes: Crawl → task only; Index → version
    and site/url; Query → `query_id` and text, no task/version.
  - Domain `DeadLetterKind.Query`, `DeadLetterEntry.RecordQuery(...)`; `RecordDeadLetter.ExecuteQueryAsync`;
    the recorder consumes `query.dead` (same handler, a third record function).
  - **Retry:** `POST /dlq/{id}/retry` on a query entry → 409 (new `RetryDeadLetterResult.NotRetryable`): nobody waits
    for the answer any more. `DeadLetterResponse.SiteId`/`Url` become nullable, `QueryText` added; OpenAPI snapshot,
    `pnpm gen:api`, the web dead-letter table shows the query text.

### 2. Hybrid retrieval (part 2)
- **`RankFusion.Merge(keyword, vector, top, k = 60)`** (Application/Search, pure, adapted from ai-labs): each list's
  1-based position gives `1 / (k + rank)`; sums decide; **ties** → smaller vector distance (nulls last), then chunk id
  (ordinal). Returns the fused score with each hit.
- **`HybridSearchQueries`** (Api/Queries, raw SQL like `SearchQueries`), over **`current_chunks`** only (current
  version, page not removed), chunker **`Structure`** (one chunker, or the same text appears twice; P19 compares them),
  optional `site`:
  - **keyword top 20:** `search_vector @@ q`, `ts_rank(search_vector, q, 1)` (ADR 0016's ranking),
    `ORDER BY rank DESC, id`. `q` = the question's stems **OR**ed (`plainto_tsquery` with `&` → `|`), because AND
    finds nothing for natural-language questions (`/ask` reuses this; found in ai-labs).
  - **vector top 20:** `JOIN embeddings e ON e.model = @model AND e.content_hash = c.content_hash`,
    `e.embedding <=> {vector}::vector` (`real[]` cast, as P16b writes), `ORDER BY distance, id`. Exact scan, on
    purpose: the HNSW index is over every cached vector, so a site/current filter after it can return fewer than 20;
    the Structure chunks are ~4k rows (measured in part 2).
  - One statement with both CTEs returns ≤ 40 candidates, each with its keyword rank (null if no match), distance,
    URL, title, heading path and a `ts_headline` snippet of the chunk text (`Snippets.ToHtml`, ADR 0016's safe HTML).
    C# fuses and takes `top`.
- **Degraded:** `IQueryEmbedder` returned null → the keyword CTE only, fused by `RankFusion` with an empty vector list
  (scores stay comparable), `degraded: true`.

### 3. Endpoint (part 2)
- `GET /search/hybrid?q=&site=&top=` (viewer, tag Search). `q` required; `top` 1–20, default 10 (validation problems,
  as `/search`); an unknown `site` simply matches nothing, as in `/search`.
- `HybridSearchResponse(bool Degraded, IReadOnlyList<HybridSearchHit> Hits)`;
  `HybridSearchHit(Guid ChunkId, Guid DocumentId, string SiteId, string Url, string Title, IReadOnlyList<string> HeadingPath, string Snippet, double? KeywordRank, double? VectorDistance, double Score)`.
- OpenAPI snapshot rewritten, `pnpm gen:api` (no web page: that is P18b's Ask page), `scraper.http` gains the request.

## Files
- **New:** `Application/Ai/{QueryEmbeddingJob,QueryEmbeddingReply,IQueryEmbedder,EmbedQuery}.cs`,
  `Application/Search/RankFusion.cs`, `Infrastructure/Messaging/RabbitMqQueryClient.cs`,
  `Worker/QueryJobConsumerService.cs`, migration `AddQueryDeadLetters`, `Api/Queries/HybridSearchQueries.cs`,
  `Contracts/HybridSearch*.cs`.
- **Changed:** `RabbitMqTopology` (`QueryKey`), `RabbitMqPublisher`, `AddCrawlQueue()`, `DeadLetterEntry` + config,
  `PostgresCrawlStore` (record/reset), `RecordDeadLetter`, `RetryDeadLetter`, `DeadLetterRecorderService`,
  `Worker/Program.cs`, `Api/Program.cs`, `SearchEndpoints.cs`, `DlqEndpoints.cs`, `DeadLetterResponse`, web DLQ table,
  `openapi.json`, `schema.d.ts`, `scraper.http`.

## Steps
**Part 1 of 2: query jobs**
- [x] 1. **Messaging:** query topology (`QueryKey`) in `AddCrawlQueue()`; `RabbitMqPublisher` gains `correlationId`
      and `replyTo`; `QueryEmbeddingJob`, `QueryEmbeddingReply`, `IQueryEmbedder` (Application/Ai).
- [x] 2. **API reply client:** `RabbitMqQueryClient` (reply queue per instance, pending requests, timeout, late and
      error replies); registered in the API.
- [x] 3. **Worker:** `EmbedQuery` (`search_query:` prefix, ledger, vector size); `QueryJobConsumerService` (deadline
      drop, reply, nack to `query.dead`).
- [x] 4. **Query dead letters:** migration `AddQueryDeadLetters`; `DeadLetterKind.Query`, `RecordQuery`;
      `RecordDeadLetter.ExecuteQueryAsync`; recorder on `query.dead`; `NotRetryable` → 409; `DeadLetterResponse`,
      OpenAPI snapshot, `pnpm gen:api`, web DLQ table.
- [x] 5. **Tests** (part 1, below).
- [x] 6. **Docs** (part 1): CHANGELOG, ADR 0020 and 0012 notes, README architecture diagram, ER diagram, manual-testing,
      STATUS, plan index (in progress), CLAUDE.md layout.

**Part 2 of 2: hybrid search**
- [x] 7. **Fusion:** `RankFusion.Merge` (Application/Search).
- [x] 8. **Retrieval:** `HybridSearchQueries` (keyword top 20, vector top 20, current `Structure` chunks, site filter,
      snippets; degraded keyword-only path).
- [x] 9. **Endpoint:** `GET /search/hybrid` (viewer), `HybridSearchResponse`/`HybridSearchHit`, OpenAPI snapshot,
      `pnpm gen:api`, `scraper.http`.
- [x] 10. **Tests** (part 2, below).
- [x] 11. **Docs** (part 2): CHANGELOG, README requirements-map row + "current as of P17", manual-testing step,
      STATUS, plan index (done), CLAUDE.md M7 tick.

## Tests
**Part 1:**
- **RabbitMQ (fake worker, `SCRAPER_TEST_RABBITMQ`):** a test consumer on `query.tasks` replies with the correlation
  id → the client returns the vector and model; no consumer → null after a 1 s timeout; a late reply is dropped and the
  next request still works; an error reply returns null before the timeout; two concurrent requests get their own
  replies; a nacked job lands in `query.dead`.
- **Unit:** `EmbedQuery` sends `search_query: …`, one ledger row, wrong size throws.
- **Postgres (`SCRAPER_TEST_POSTGRES`):** a query dead letter is recorded once (twice → one row), reset gives
  `NotRetryable`; the new CHECK refuses a query entry with a task.
- **API (in memory):** `/dlq` lists a query entry (null site/url); retry → 409.

**Part 2:**
- **Unit, fusion maths:** exact RRF values (`1/61 + 1/62`), an item in both lists beats one in a single list at the
  same rank, tie → distance → id, `top` cut, empty lists, degraded (keyword only) order unchanged.
- **Postgres:** site filter returns only that site; **current chunks only** (version 1's chunk, and a removed page's,
  never returned); keyword rank null for a vector-only hit; the other model's vectors ignored.
- **API (in memory, fake `IQueryEmbedder`):** auth matrix entry (anonymous 401, viewer 200) and the coverage guard;
  validation (`q` missing, `top` 0/21); fake returns null → `degraded: true`, keyword hits; OpenAPI snapshot.

**Verification:** `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test` with `SCRAPER_TEST_POSTGRES`,
`SCRAPER_TEST_RABBITMQ`, `SCRAPER_TEST_REDIS`; `pnpm typecheck lint test`. On the stack (2026-12-09 data, embedded):
`GET /search/hybrid?q=how do I use withCredentials&site=jenkins-io` → hits with both scores; `model_calls` gains one
Embed row; `docker compose stop ollama` → same request answers after the timeout with `degraded: true`, and `/dlq`
shows a query entry; record latency of both paths in `## Changes`.

## Docs (same commits)
CHANGELOG (Added, Database, Configuration none); ADR 0020 and 0012 "Updated" notes (query topology, no retry tiers,
query dead letters); README requirements-map row + architecture diagram (query queue, reply queue) + "current as of
P17"; manual-testing: new step (hybrid search, stop Ollama → degraded + `/dlq` query row), ER diagram
(`dead_letter_entries`), crawl-sequence untouched; STATUS; plan index; CLAUDE.md layout + M7 tick on close.

## Decisions & trade-offs
- Worker embeds, API searches: the reply is one vector; no model or key in the API (ADR 0020), no SQL in the worker
  for reads.
- Deadline in the message instead of a broker TTL: an expired message would be dead-lettered and fill `/dlq` with
  timeouts that aren't failures.
- Exact vector scan over a filtered set instead of HNSW + iterative scan: correct top 20 with filters, small corpus.
- Fixed chunker (`Structure`) instead of a `chunker` parameter: the prompt's parameters only.

## Alternatives considered
- **The worker runs the whole hybrid search and replies with hits:** read SQL in the worker and a large reply; the API
  already owns the read queries and runs the keyword-only fallback itself anyway.
- **A broker TTL on query jobs:** expired jobs would be dead-lettered into `/dlq` as if they had failed.
- **HNSW with a post-filter:** can return fewer than 20 hits once the site and current-version filters apply.
- **A `chunker` query parameter:** not in the requested endpoint shape.

## Out of scope
`/ask` and its 504 (P18a), any web page (P18b), re-ranking (P21), autoscaling on `query.tasks`, caching query vectors.

## Changes
- **2026-12-11: Part 1 of 2 implemented (query jobs).**
  - **As planned:** the `query` topology (no retry tiers), `RabbitMqPublisher` with a correlation id and reply-to,
    `RabbitMqQueryClient` (API), `EmbedQuery` and `QueryJobConsumerService` (worker), the recorder on `query.dead`,
    migration `AddQueryDeadLetters`, `NotRetryable` → 409, `DeadLetterResponse` (`queryText`; nullable `siteId`, `url`),
    OpenAPI snapshot, `pnpm gen:api`, the web dead-letter table.
  - **The job carries its id in the body** (`QueryEmbeddingJob(Id, Text, Deadline)`), as well as in the correlation id:
    the dead-letter recorder only gets the body, and the id is the entry's natural key.
  - **A failed job is published to `query.dlx` with its error as `x-reason`, then acked,** instead of the planned nack:
    a broker rejection carries no reason, and `/dlq` would show "rejected" instead of the error. If that publish fails,
    the job is nacked without requeue (the broker dead-letters it without the reason).
  - **The reply queue is named by the client** (`query.reply.<guid>`) instead of server-named, so the client's
    automatic topology recovery re-declares it under the same name after a broker restart; and the client re-declares it
    when its channel is closed. One deadline covers the whole round trip (publish included), so a blocked broker can't
    hold a search past the timeout.
  - **No `DeadLetterEntry.RecordQuery` factory:** the store writes query entries in SQL, as it does index entries, so a
    factory would have no caller.
  - **Tests:** `RabbitMqQueryClientTests` (6, real broker, fake worker: reply, timeout, error reply, late reply then the
    next request, concurrent requests, rejection to `query.dead`; stable over 3 runs), `EmbedQueryTests` (2),
    `PostgresCrawlStoreTests` (+2: recorded once and not retryable; the CHECK), `DlqTests` (+1: listed with its question,
    retry 409), the web table (+1: question, "—" site, no Retry).
  - **Verified:** `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test` with `SCRAPER_TEST_POSTGRES`,
    `SCRAPER_TEST_RABBITMQ` and `SCRAPER_TEST_REDIS` (all pass; only the browser and paid/Ollama smoke tests skipped);
    `pnpm typecheck`, `pnpm lint`, `pnpm test`. On the local stack (rebuilt migrator, API, 2 workers): the migrator
    applied `AddQueryDeadLetters`; both workers log `Consuming query.tasks`; manual-testing step 20 run as written gave a
    768-dimension reply with the matching correlation id and an Embed row in `model_calls` (20 tokens); with Ollama
    stopped the reply carried the error, `/dlq` listed the question with a null site and URL, and its retry answered 409.
    A reply to a reply queue that doesn't exist was logged (`NO_ROUTE`) and the job acked. README architecture diagram
    rendered with the pinned mermaid-cli image.
- **2026-12-11: Part 1 merged** (PR #34, after the plan's #33). CI's first run on #33 failed in
  `RabbitMqConsumerTests.A_graceful_stop_finishes_and_acks_the_in_flight_message`, a test that had also failed on `main`
  before (a docs-only PR, so not caused by it); the re-run passed. Cause found: `RabbitMqConsumer` records the in-flight
  task only after the handler has started, so a stop at that moment doesn't wait for it (the message is redelivered,
  not lost). A one-line fix is proposed for its own PR, not built here.
- **2026-12-11: Part 2 of 2 implemented (hybrid search).**
  - **`RankFusion.Merge(candidates, top)` takes the candidates with their positions** (`RankedChunk`: keyword position,
    vector position, distance) instead of two lists: the SQL already numbers each ranking (`row_number`), so the C#
    side only adds `1 / (60 + position)` and breaks ties. Same maths as planned.
  - **Every candidate gets both scores where they exist:** `keywordRank` is null only when the chunk has no word of the
    question (not merely outside the keyword top 20), and `vectorDistance` only when there is no vector (degraded, or
    the chunk isn't embedded yet). Both are computed for at most 40 rows.
  - **Degraded without a second SQL text:** without a vector the model parameter is `''`, so the vector ranking and the
    distances join no embedding and the placeholder vector is never compared.
  - **Tests:** the planned Postgres tests run through the API (`HybridSearchTests`, a fixture of documents written by
    the real store and embedded with chosen vectors: fusion over both lists, site filter, current chunks only, removed
    pages, another model's vectors, degraded, `top`, validation), with a `FakeQueryEmbedder` in `ApiFactory`;
    `RankFusionTests` (6). Also `EndpointMatrix` (auth matrix and coverage guard) and `OpenApiTests`' list of
    operations gain the endpoint.
  - **Manual-testing step 20 rewritten** around the endpoint: part 1's management-API walkthrough no longer applies.
  - **Measured** on the local stack (the 2026-12-09 crawl, embedded): 3,933 current Structure chunks; the exact vector
    scan takes 59 ms (`EXPLAIN ANALYZE`); `/search/hybrid` answers in 0.12 s with a warm model (0.53 s for the first
    call), 0.13 s degraded with Ollama stopped (error reply, plus a `/dlq` query row), and 30.0 s degraded with no
    worker (the default timeout); once the workers were back, the waiting job was dropped as past its deadline. The
    question "how do I use withCredentials in a pipeline" on jenkins-io ranks the Jenkinsfile page's "Handling
    credentials" section first, found by both rankings.
  - **Verified:** `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test` with `SCRAPER_TEST_POSTGRES`,
    `SCRAPER_TEST_RABBITMQ` and `SCRAPER_TEST_REDIS` (all pass; only the browser and paid/Ollama smoke tests skipped);
    `pnpm typecheck`, `pnpm lint`, `pnpm test`; README diagram rendered with the pinned mermaid-cli image.
