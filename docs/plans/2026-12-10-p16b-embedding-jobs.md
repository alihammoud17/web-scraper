# P16b: Embedding jobs and re-indexing

- **Date:** 2026-12-10
- **Milestone:** M7 RAG core
- **Branches:** `p16b-plan` (this plan), `p16b-embedding-jobs` (PR 1), `p16b-reindex` (PR 2), `p16b-index-dead-letters` (PR 3)
- **Goal:** every chunk of a new version is embedded by a queued job on a worker after the version commits; vectors in
  pgvector (HNSW, cosine), every model call in `model_calls`, embeddings cached by (model, chunk hash); a backfill
  command for what is already stored.
- **Status:** done
- **Approval:** approved in plan mode

## Delivery: one plan, three PRs (the ~1,000-line limit)
Everything in the request comes to about **2,300 changed lines** (generated files not counted), so this plan goes in its
own docs PR and is delivered in three PRs, stacked in this order (see Changes, 2026-12-10):
- **PR 1, embedding jobs (about 1,250 lines):** request items 1, 2 and 3, and the item-6 tests that need neither the
  backfill nor a DLQ row.
- **PR 2, re-indexing (about 250 lines):** the backfill command of item 5 (with the chunk backfill P16a moved here), its
  tests, and item 7 (the measurement).
- **PR 3, dead letters for any job kind (about 600 lines):** item 4, the chunk `tsvector` of item 5, and the item-6
  "Ollama down" test through to the `/dlq` row.

**Until PR 2,** only versions written after PR 1 get embeddings. **Until PR 3,** an index job that gives up lands in
`index.dead` and stays there. It is visible in the RabbitMQ management UI, it has no `/dlq` row yet, and nothing is
lost: PR 3's recorder records what is waiting there when it starts.

## Why
P17 searches chunk vectors and P18a cites them, so the chunks need embeddings. ADR 0020 says model calls never run
inside the fetch transaction. They run as their own queued jobs with the existing retries (ADR 0012), they are cached
by content hash, and every call is a ledger row.

## Findings that shape the plan
1. **`RabbitMqTopology` already takes a prefix** (tests use it). `new RabbitMqTopology("index")` gives `index`,
   `index.tasks` (quorum, delivery limit 5, DLX `index.dlx`), `index.retry.<tier>` and `index.dead` with no new topology code.
2. **`CompleteTaskAsync` returns only the queued children,** so `ProcessCrawlTask` can't tell whether a new version was
   written. The store knows (the `inserted.Count == 1` branch of `WriteDocumentAsync`).
3. **The chunk backfill code exists** on the local branch `p16b-chunk-backfill` (`ChunkBackfill`, `ChunkWriter`). It is
   reused as it is.
4. **No Pgvector NuGet package.** Writes pass a `real[]` parameter cast to `vector` in SQL (`{floats}::vector`). P17's
   query uses the same cast. So the `embeddings` table stays out of the EF model and its migration is hand-written SQL.
   No package to ask for.
5. **`model_calls.cache_hit` already exists** (P15b: "P16b's cache writes the hits"). `LedgerEmbeddingGenerator`
   already writes one row per call.
6. **`FailureClassifier`** already treats `HttpRequestException` and timeouts as transient. So "Ollama down" is a
   transient failure with no new rule, and `RetryPolicy.DecideFailure` gives retry tiers, then a dead letter.
7. **Two huge generated jenkins.io Pipeline steps-reference pages** give thousands of chunks each (P16a's live run: 25,036
   chunks over 902 versions). One index job for such a version runs for minutes. That affects shutdown and the
   broker's consumer timeout (see Decisions).

## Design

### Queue (request item 1)
- **Topology:** a second `RabbitMqTopology("index")`, registered as a keyed singleton (`"index"`). It has the same retry
  tiers (`RetryOptions.Delays`) and its own DLX and dead queue.
- **Message:** `IndexJobMessage(Guid DocumentVersionId, int Attempt)` (Application), with `NextAttempt()` like
  `CrawlTaskMessage`. Message id `index:{versionId}:{attempt}`.
- **Port:** `IIndexQueue.PublishAsync(IReadOnlyList<IndexJobMessage>)` in Application. It is a port (Application →
  Infrastructure), with the RabbitMQ class and a test fake as its implementations.
- **Publisher:** the confirmed-channel code moves out of `RabbitMqTaskQueue` into a concrete `RabbitMqPublisher`, which
  publishes bytes on a topology: persistent, mandatory, confirmed, with `x-attempt` and `x-reason`. `RabbitMqTaskQueue`
  and the new `RabbitMqIndexQueue` both use it. Their behaviour doesn't change, and the existing RabbitMQ tests prove it.
- **Publish after commit:** `CompleteTaskAsync` returns `TaskCommitted(Children, NewVersionId?)`. `ProcessCrawlTask`
  then commits, marks children seen, publishes the children, publishes the index job if `NewVersionId` is set, and only
  then acks. An unchanged re-crawl or a revert has no new version, so it publishes no job (a revert's old version is
  already embedded, or the backfill covers it).
- **A crash between the commit and the publish:** the crawl message is unacked, so the broker redelivers it.
  `TryStartTaskAsync` finds the task finished and takes the existing duplicate path, which already re-publishes the
  queued children. It now also publishes an index job for the page's current version (`GetPageVersionAsync(taskId)`).
  That is the same outbox rule as ADR 0012, with the version row as the outbox. A redundant job costs nothing: every
  chunk is a cache hit. If the index publish itself fails (broker down), `ProcessCrawlTask` throws a transient error,
  the task retries, and the retry takes the same duplicate path. The backfill command is the last safety net.

### Embedding job (request items 2 and 3)
- **`IndexVersion`** (Application, `Ai/`): `HandleAsync(IndexJobMessage) → TaskDisposition` (the existing type).
  1. `IEmbeddingStore.GetPendingAsync(versionId, model)` returns the version's chunks (both chunkers) **whose
     (model, content_hash) has no embedding yet**, deduplicated by hash, plus how many chunks were already cached.
  2. It embeds the misses in **batches of 32**. Each input is `"search_document: " + embed_text`. Each batch is one
     call through the ledger-wrapped `IEmbeddingGenerator`, so one `model_calls` row per call.
  3. After each batch, `IEmbeddingStore.SaveAsync(model, hash → vector)` writes
     `INSERT … ON CONFLICT (model, content_hash) DO NOTHING` in its own short transaction. A job cut off halfway keeps
     its finished batches, and the redelivered job carries on from there.
  4. **A cache hit costs nothing:** it makes no model call. If the job had hits, it writes one ledger row:
     `kind = Embed`, `cache_hit = true`, `cost_usd = 0`, `input_tokens = 0`, duration 0.
  5. **Failures:** classified by `IFailureClassifier`, then `RetryPolicy.DecideFailure`. Transient (Ollama down, a
     timeout, the database briefly down) means `Retry` through `index.retry.<tier>`, up to `MaxAttempts`, then
     `DeadLetter` to `index.dlx`. A wrong vector size or any other unknown error means a nack, and the broker
     dead-letters it.
  6. A version with no chunks, or with every chunk cached, is acked with no model call.
- **Port `IEmbeddingStore`** (Application), with two implementations: `PostgresEmbeddingStore` (Infrastructure) and the
  test fake.
- **Table `embeddings`** (migration `AddEmbeddings`, hand-written SQL):
  `model text, content_hash text, embedding vector(768) NOT NULL, created_at timestamptz`, `PRIMARY KEY (model, content_hash)`,
  `CREATE INDEX … USING hnsw (embedding vector_cosine_ops)`. Chunks reach their vector by
  `JOIN embeddings e ON e.content_hash = c.content_hash AND e.model = @model`. There is no FK: the cache is shared
  across versions and documents. Nothing is ever deleted.
- **"Version 2 replaces only that page's chunks"** needs no delete. Version 2's chunks are written with the version
  (P16a), `current_chunks` switches to them, unchanged text is a cache hit, and other pages' rows aren't touched.
- **Consumer:** `IndexJobConsumerService` (Worker). It is `CrawlTaskConsumerService`'s loop on `index.tasks` (prefetch 1,
  manual ack after the last batch commits; Retry → retry tier, then ack; DeadLetter → `index.dlx`, then ack; unknown
  error → nack without requeue), with `IndexVersion` instead of `ProcessCrawlTask`. Every worker runs both consumers.

### Backfill command (request item 5, PR 2)
- **`dotnet Scraper.Worker.dll --reindex`**, run as `docker compose run --rm worker --reindex`. It builds the worker's
  host, runs the steps below and exits without starting the consumers. It lives in the worker, not the migrator,
  because it needs the configured embedding model name, which is worker-only (`Ai__Embedding__Model`).
  1. `ChunkBackfill.RunAsync` (from the branch) chunks every current version that has no chunks.
  2. It enqueues one `IndexJobMessage` for every **current** version that has a chunk with no embedding for the
     configured model (keyset-paged, confirmed publishes).
- **Idempotent:** chunk inserts are `ON CONFLICT`, and a second run, once the jobs are done, finds nothing to enqueue.
  A run while jobs are still queued enqueues duplicates, and those are all cache hits.
- The P16a branch's migrator call to `ChunkBackfill` is **not** taken: one explicit command does both steps in order.

### Dead letters for any job kind (request item 4, PR 3)
- **`dead_letter_entries`** (migration `AddIndexDeadLetters`):
  - `kind text NOT NULL DEFAULT 'crawl'` (`crawl` | `index`);
  - `crawl_task_id` becomes nullable;
  - new `document_version_id uuid NULL` (FK, `ON DELETE RESTRICT`) with a unique index. A nullable unique index allows
    many NULLs, like the existing one on `crawl_task_id`;
  - a CHECK: a crawl entry has a task and no version, an index entry has a version and no task;
  - `site_id` and `url` stay required. For an index entry they are the version's page, so the `/dlq` columns still mean
    something.
- **Domain:** `DeadLetterEntry` gains `Kind` (enum `DeadLetterKind`, stored as text), a nullable `CrawlTaskId` and a
  nullable `DocumentVersionId`; `RecordIndex(…)` beside `Record(…)`.
- **Recorder:** `DeadLetterRecorderService` starts a second `RabbitMqConsumer` on `index.dead`. Its handler reads an
  `IndexJobMessage` and calls `RecordDeadLetter.ExecuteIndexAsync`, which calls
  `store.RecordIndexDeadLetterAsync`: `INSERT … SELECT` from version → document → page,
  `ON CONFLICT (document_version_id) DO UPDATE` (same fields as the crawl upsert). No job completion check: an index job
  belongs to no crawl job.
- **Retry:** `ResetDeadLetterAsync` reads the entry's kind first. A crawl entry keeps today's path. An index entry sets
  `retried_at` and returns the new case `RetryDeadLetterResult.RequeuedIndex(IndexJobMessage(versionId, Attempt: 1))`,
  which `RetryDeadLetter` publishes through `IIndexQueue`. The API therefore registers `RabbitMqIndexQueue` (in
  `AddCrawlQueue()`) and maps both `Requeued` cases to 202.
- **`GET /dlq`:** a left join to `crawl_tasks`. `DeadLetterResponse` gains `Kind`, and `TaskId` and `CrawlJobId` become
  nullable. Then the OpenAPI snapshot is rewritten and `pnpm gen:api` run. The web dead-letter table shows the kind and
  no crawl link for an index entry.
- **Chunk `tsvector`:** `chunks.search_vector tsvector GENERATED ALWAYS AS (to_tsvector('english'::regconfig, embed_text)) STORED`,
  with a GIN index. It is built from `embed_text` (title, heading path and text), which is exactly what is embedded, so
  P17's two scores see the same text. A stored generated column fills the existing rows during the migration and needs
  no store change. `current_chunks` is recreated so it includes the column (a view's `*` is expanded when it is
  created).

## Steps
**PR 1: embedding jobs**
- [x] 2. **Messaging:** `IndexJobMessage`, `IIndexQueue` (Application); `RabbitMqPublisher` extracted;
      `RabbitMqIndexQueue`; the keyed `"index"` topology in `AddCrawlQueue()` (the worker publishes; the API doesn't
      until PR 3).
- [x] 3. **Store and use case:** `TaskCommitted`, with `NewVersionId` from `WriteDocumentAsync`;
      `GetPageVersionAsync(taskId)`; `ProcessCrawlTask` publishes after commit and on the duplicate path.
- [x] 4. **Embedding:** `IEmbeddingStore`, `IndexVersion` (Application); `PostgresEmbeddingStore`; migration
      `AddEmbeddings` (table + HNSW).
- [x] 5. **Worker:** `IndexJobConsumerService`.
- [x] 6. **Tests** (below, PR 1).
- [x] 8. **Docs:** CHANGELOG (Added, Database); ADR 0012 "Updated" note (the `index` topology, same rules); README
      architecture diagram (index queue) + "current as of P16b" + requirements-map row; manual-testing: new step
      (`model_calls` with cache hits, embeddings per site, Ollama stopped → retries → `index.dead`), ER
      diagram gains `embeddings`, the crawl sequence gains the index publish; STATUS; plan index (P16b in progress);
      CLAUDE.md layout.

**PR 2: re-indexing**
- [x] 1. **Chunk backfill:** bring `ChunkBackfill` + `ChunkWriter` from `p16b-chunk-backfill`; the store's
      `InsertChunkAsync` uses `ChunkWriter`.
- [x] 5b. **`--reindex`** in the worker's `Program.cs` (`IndexBackfill`).
- [x] 6b. **Tests** (below, PR 2).
- [x] 7. **Measure** on the 2026-12-09 live data (below).
- [x] 8b. **Docs:** CHANGELOG; manual-testing step 19 gains `--reindex`; README, STATUS and CLAUDE.md mention it.

**PR 3: dead letters for any job kind + chunk `tsvector`**
- [x] 9. **Database and domain:** migration `AddIndexDeadLetters` (dead-letter columns, CHECK, unique index; chunk
      `search_vector` + GIN; `current_chunks` recreated); `DeadLetterEntry` and its configuration.
- [x] 10. **Recording and retry:** the index consumer in `DeadLetterRecorderService`; `RecordIndexDeadLetterAsync`;
      `ResetDeadLetterAsync` by kind; `RetryDeadLetter` publishes `RequeuedIndex`; the API registers the index queue.
- [x] 11. **API and web:** `/dlq` query and `DeadLetterResponse`; OpenAPI snapshot + `pnpm gen:api`; the web table.
- [x] 12. **Tests** (below, PR 3).
- [x] 13. **Docs:** CHANGELOG (Changed, Database); ADR 0012 note (dead letters of both kinds); manual-testing:
      Ollama stopped → retries → `/dlq` index row → Ollama started → retry → embedded; ER diagram (`dead_letter_entries`
      columns, chunk `search_vector`); STATUS; plan done in the index; CLAUDE.md M7 tick.

## Tests
**PR 1:**
- **Unit** (`tests/Scraper.Application.Tests`, fakes for `IEmbeddingStore`, `IEmbeddingGenerator`, `IIndexQueue`):
  - **an unchanged chunk isn't re-embedded:** with 3 chunks, 2 of them cached, the generator gets exactly 1 input, it
    starts with `search_document: `, and one cache-hit ledger row is written;
  - batching: 70 misses → calls of 32, 32 and 6;
  - **Ollama down:** the generator throws `HttpRequestException`. Attempts 1 to 4 give `Retry` with the tier delays,
    attempt 5 (`MaxAttempts`) gives `DeadLetter`;
  - `ProcessCrawlTask`: a new version publishes one index job after the children; an unchanged re-crawl publishes none;
    a duplicate delivery re-publishes the page's version job.
- **Postgres** (`SCRAPER_TEST_POSTGRES`):
  - **version 2 replaces only that page's chunks:** two pages are written and indexed. Page A's version 2 changes one
    paragraph. Indexing it sends only the changed chunks' texts to the fake generator. `current_chunks` for A lists
    only version 2's chunks, all with embeddings, and page B's rows and embeddings are unchanged;
  - saving the same (model, hash) twice keeps one row.
- **RabbitMQ** (`SCRAPER_TEST_RABBITMQ`): the `index` prefix declares beside `crawl`; a retry published to
  `index.retry.<tier>` comes back to `index.tasks`; a dead letter reaches `index.dead`, not `crawl.dead`.
- Existing suites unchanged (the publisher refactor and the `TaskCommitted` return type).

**PR 2:**
- **Postgres:** `--reindex`'s query enqueues only current versions with an unembedded chunk, and nothing the second
  time once they are indexed; the chunk backfill test from the branch (a version without chunks is chunked once).

**PR 3:**
- **Postgres:**
  - an index dead letter is recorded with `kind = index` and its page's site and URL; recording it twice keeps one
    row;
  - resetting it gives `RequeuedIndex` and sets `retried_at`;
  - crawl entries behave as before (the existing tests pass unchanged);
  - the CHECK refuses an entry with both a task and a version;
  - the chunk `search_vector` exists for the backfilled rows and matches a word from the chunk's title.
- **RabbitMQ + Postgres:** **Ollama down → retries → DLQ, to the end.** An index job runs with a generator that always
  throws `HttpRequestException`, with short test tiers and `MaxAttempts` 2. The job retries once, reaches
  `index.dead`, and the recorder writes the `/dlq` row.
- **API** (in memory): `GET /dlq` lists a crawl and an index entry (`kind`, null task for the index entry);
  `POST /dlq/{id}/retry` on the index entry gives 202 and the fake index queue receives attempt 1; the role matrix and
  the OpenAPI snapshot are updated.
- **Web:** the dead-letter table test renders an index entry with no crawl link.

## Measurement (request item 7)
On the local stack with the 2026-12-09 crawl: `--reindex`, then the numbers come from SQL.
- **Totals:** chunks per chunker, distinct hashes (the cache's saving), embedding calls, total and mean call duration
  (`model_calls.duration_ms`), wall time (first `called_at` to last), tokens (`sum(input_tokens)`).
- **Token source:** if Ollama reports no token counts through the adapter, `input_tokens` is null. The plan then
  reports the estimated `chunks.token_count` and says so.
- **The two steps-reference pages:** their chunk counts, their share of all chunks and of the embedding time, and the
  length of each one's job.
- **Where the results go:** `docs/report/evidence/p16b-embedding.txt` (the queries and their output) and this plan's
  `## Changes`.
- **A second `--reindex`:** it must enqueue 0 jobs, and it must make 0 model calls.

## Decisions & trade-offs
- **Both chunkers are embedded:** P19 compares them. Identical text is embedded once (the cache key is the hash). The
  measurement shows the cost.
- **Embed the named version even if it's no longer current:** simpler than a currency check, and a revert can make it
  current again with no new job.
- **A cache table keyed by (model, hash), not a vector column on `chunks`:** that is the cache ADR 0020 asks for. The
  same text is never embedded twice across versions or documents, and changing the model needs no update of chunk rows.
- **Per-batch commits, ack at the end:** a long job (the steps pages) that is cut off resumes from the cache when it is
  redelivered. That covers SIGTERM past the 25 s shutdown deadline and RabbitMQ's 30-minute consumer timeout. If the
  measurement shows one of those jobs near 30 minutes, the plan records it and proposes a fix in one line; it doesn't
  build one.
- **Same `RetryOptions` and `MaxAttempts` as crawl tasks:** no new settings.
- **Batch size 32 is a constant,** not a setting.
- **The autoscaler still watches `crawl.tasks` only:** not asked for; noted.

## Alternatives considered
- **Embedding inside the fetch transaction:** ADR 0020 rules it out.
- **A transactional outbox table for index jobs:** the duplicate-delivery path plus the version row already give the
  guarantee (ADR 0012 rejected a separate outbox for the same reason).
- **Index jobs on the crawl queue with a kind header:** they would share the delivery-limit and DLQ semantics, and the
  recorder couldn't tell the messages apart. A separate prefix is free.
- **Adding the Pgvector NuGet package:** it isn't needed for writes or SQL queries, and it would need approval.

## Out of scope
- `/search/hybrid` and query-time request-reply (P17); autoscaling on `index.tasks`.

## Size estimate
Generated files (migration designers, snapshot, `openapi.json`, `schema.d.ts`) aren't counted.

| PR | Code | Tests | Docs | Migration SQL | Total |
|---|---|---|---|---|---|
| PR 1 | about 720 | about 480 | about 110 | about 30 | about 1,250 (measured before the split) |
| PR 2 | about 130 | about 70 | about 50 | none | about 250 |
| PR 3 | about 250 | about 220 | about 100 | about 30 | about 600 |
| This plan | | | about 260 | | about 260 |

## Changes
- **2026-12-10: Three implementation PRs instead of two, and the plan in its own docs PR.**
  - **Why:** PR 1 as approved (embedding jobs plus `--reindex`) came to about 1,480 changed lines without the plan, and
    about 1,730 with it: the code was about 800 lines against the estimated 520 (the index consumer repeats the crawl
    consumer's ack and retry loop, about 120 lines), and the tests about 555 against 380. That is over the ~1,000
    (±200) limit. Decided with the user: the plan goes in its own docs PR (as P16a's #24 did), `--reindex` (with the
    chunk backfill and `ChunkWriter`) and the measurement move to a new PR 2, and the dead letters become PR 3.
  - **Effect:** steps and tests are regrouped by PR; their numbers stay as approved (1 and 7 move to PR 2, 5 and 6 are
    split), so the Changes entries can refer to them.
- **2026-12-10: PR 1 implementation (embedding jobs).**
  - **`EmbeddingModel` record** (Application, not in the plan): the configured model name and vector size, registered by
    `AddModels()` from the existing `Ai__Embedding__Model` and `Ai__Embedding__Dimensions`. `IndexVersion` needs the name
    for the cache key and checks every vector's size against it; no new setting.
  - **A wrong vector count or size throws** `InvalidOperationException`: an unknown failure, so the consumer rejects the
    job and the broker dead-letters it (as planned for "a wrong vector size"), and nothing is stored.
  - **`IndexVersion` lives in `Application/Ai/`** beside the ledger decorators, as planned; the worker registers it.
  - **Tests beyond the plan's list:** a version with every chunk cached makes no call; a vector of the wrong size is
    thrown and nothing is stored; `CompleteTaskAsync` reports a new version once (not for a redelivery or an unchanged
    re-crawl) and `GetPageVersionAsync` finds it; an index job lands confirmed and persistent in `index.tasks`, not
    `crawl.tasks`.
  - **Verified:** `dotnet test` with `SCRAPER_TEST_POSTGRES`, `SCRAPER_TEST_RABBITMQ` and `SCRAPER_TEST_REDIS` (all
    suites pass; only the browser and paid/Ollama smoke tests skipped), `dotnet format --verify-no-changes`. On the
    local stack the migrator applied `AddEmbeddings` and both workers consumed `index.tasks` with no failure (the run
    measured in PR 2).
- **2026-12-10: PR 2 implementation (re-indexing) and the measurement.**
  - **`--reindex` as planned:** `ChunkBackfill` and `ChunkWriter` from the P16a branch, unchanged; `IndexBackfill`
    (keyset-paged, 500 versions per publish). Tests: the chunk backfill (from the branch) and `--reindex` enqueuing
    only current versions with an unembedded chunk, then nothing.
  - **Measured** on the 2026-12-09 crawl, 2 workers, Ollama on the CPU (full output:
    `docs/report/evidence/p16b-embedding.txt`):
    - 25,038 current chunks (Structure 3,933; SentenceWindow 21,105), **22,202 distinct texts**: the cache saved 11%
      of the calls' inputs. Every current chunk has a vector.
    - **1,302 embedding calls, 3,460,971 tokens** (reported by Ollama, so the null-tokens fallback wasn't needed), cost
      $0; mean 7.4 s per call, 160 minutes of call time; **80.5 minutes wall**. The estimate (characters / 4, P16a)
      came to 3,319,297 tokens for the same texts: 4% under, plus the task prefix.
    - **Ollama is the bottleneck:** it ran at about 400% CPU (four cores) while the workers idled, so a second worker
      added little. More workers won't make embedding faster on this machine.
    - **The two generated steps-reference pages:** `build-steps-from-json` has 8,399 chunks (33.5% of all) and took
      **29.6 minutes as one job**; `/doc/pipeline/steps/` has 917 chunks and took 4.3 minutes. The median job took
      5.6 s.
    - A second `--reindex` enqueued 0 jobs and made 0 model calls.
  - **Risk found: the largest job finished 23 seconds under RabbitMQ's 30-minute consumer timeout.** Past it, the
    broker closes the channel and redelivers the job; the stored batches survive (cache hits), so the redelivery
    resumes, but each delivery that times out counts toward the delivery limit of 5. Not fixed here, as the plan says.
    **Proposed fix (one line, not built):** an index job stores at most 64 batches (2,048 texts, about 8 minutes here),
    then re-publishes itself for the same version (attempt 1) and acks; the cache makes the next one resume.
- **2026-12-10: The batch limit per job, approved by the user for PR 2.**
  - **What:** `IndexVersion` stores at most `MaxBatchesPerJob` = 64 batches (2,048 texts), then publishes a
    continuation job for the same version (attempt 1, confirmed) before it returns, so the consumer acks only after
    the rest is safely queued. The cache makes the continuation start where the job stopped.
    `build-steps-from-json` (6,118 distinct texts) becomes 3 jobs of about 8 minutes each, and other versions' jobs
    can run between them.
  - **Why:** the measured 29.6-minute job left 23 seconds before RabbitMQ's consumer timeout; each timeout is a
    redelivery that counts toward the delivery limit of 5. Raising the broker's `consumer_timeout` was rejected: it
    hides the problem and still lets a job run without bound.
  - **Tests:** `IndexVersionTests`: a version with 50 texts over the limit makes 64 calls, stores 2,048, publishes one
    continuation, and the continuation embeds only the remaining 50 and publishes none.
- **2026-12-10: PR 3 implementation (dead letters of both kinds, chunk `tsvector`).**
  - **As planned:** migration `AddIndexDeadLetters` (`kind`, nullable `crawl_task_id`, `document_version_id` with a
    unique index and an FK, the CHECK; `chunks.search_vector` generated from `embed_text` with a GIN index;
    `current_chunks` recreated in `Up` and `Down`); `DeadLetterKind`; the recorder consumes `index.dead` beside
    `crawl.dead` (one handler, the message type and record call passed in); `RecordIndexDeadLetterAsync` takes the site
    and URL from the version's page; `/dlq` left-joins the tasks; the web table shows the kind.
  - **Added: `RetryDeadLetterResult.AlreadyRetried`** (409). A second retry of a crawl entry is caught by its task's
    status (`NotDeadLettered`); an index entry has no task, so its own `retried_at` decides. The reset locks the entry
    row (`FOR UPDATE`) as the crawl path locks the task.
  - **`DeadLetterResponse` gains `Kind` and `DocumentVersionId`;** `TaskId` and `CrawlJobId` became nullable. Kind is a
    string (`Crawl` | `Index`), as `Status` is elsewhere in the contract. OpenAPI snapshot rewritten, `pnpm gen:api` run.
  - **The end-to-end "Ollama down" test drives the consumers' steps in order,** not the hosted services: `IndexVersion`
    with a failing generator → `Retry` → a real retry tier → redelivered as attempt 2 → `DeadLetter` → `index.dead` →
    `RecordDeadLetter.ExecuteIndexAsync` → the row. The hosted loops mirror the crawl ones and there is no Worker test
    project; one would be a new project for one test. A `RabbitPostgresFact` attribute skips it unless both are set.
  - **Tests:** `RetryDeadLetterTests` (+2), `PostgresIndexingTests` (+4: record, upsert and retry once; the CHECK; the
    chunk vector through the view, stemmed; Ollama down to the row), `ModelTests` (the new natural key), `DlqTests`
    (index entry listed with no task, 202 then 409, the fake index queue gets attempt 1), the web table's first test.
- **2026-12-11: Closed out.**
  - Merged as four PRs: #28 (the plan), #29 (embedding jobs), #30 (`--reindex`, the measurement and the batch limit)
    and #31 (dead letters of both kinds and the chunk `tsvector`). Each stayed under the size limit, and CI passed on
    all four (#29's first e2e run failed on the runner's font packages; the re-run passed).
  - #29 was first opened on the plan's branch; once #28 was squash-merged it was rebased onto `main` with the same
    content.

