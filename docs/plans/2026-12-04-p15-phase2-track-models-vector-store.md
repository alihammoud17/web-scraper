# P15: Phase 2 foundations: track, models and vector store

- **Date:** 2026-12-04
- **Milestone:** M7 RAG core
- **Branch:** `claude/project-thread-kob9tu` (from `main` at `e961795`)
- **Goal:** Decide and record the three choices every later Phase 2 plan depends on (the Part C track, the models, the
  vector store) and lay only the plumbing they need: pgvector in the database, one model interface the workers use, and
  a ledger of model calls for the cost report. No chunking, retrieval or answering yet (P16–P18).
- **Status:** planned
- **Approval:** draft for review (2026-12-04), not yet confirmed via /save-plan

## Inputs
- The Phase 2 brief (uploaded 2026-12-04, dated 2026-11-22). Its full list of instructions and deliverables is in the
  project files at `phase2/requirements-checklist.md`.
- Ali, 2026-12-04: start with RAG; GraphRAG is optional and only if time is left (the instructor's words). Ali then
  chose to **declare Track 1 (GraphRAG)** and fall back to Track 2 if GraphRAG doesn't happen, because the brief allows
  switching from Track 1 to Track 2 at any time but says nothing about the reverse.
- `ai-labs` (read-only), the `AiLab.Rag` host and what it uses: `AskService`, `CitationCheck`, `RankFusion`,
  `HeadingChunker`, `TextVectorStore`/`PostgresKeywordSearch`, `ModelPrices`, `prompts/ask-v1.md`, and the measured
  results in its `experiments.md` §11–17.

## Drift check (read 2026-12-04)
Read: `CLAUDE.md`, `docs/STATUS.md`, `docs/plans/README.md`, the P14 plan (format), ADRs 0010, 0012, 0013, 0016,
`docker-compose.yml`, `Directory.Packages.props`, `RabbitMqTopology`, `docs/compliance/sites.md` (Phase 2 gate), the
report's Phase 2 notes and limitations.

| # | Drift / gap | Effect on P15 |
|---|---|---|
| 1 | Compose runs **`postgres:17-alpine`**, which has no pgvector | Step 3 swaps it for `pgvector/pgvector:pg17` (same PostgreSQL major) |
| 2 | **ADR 0013 chose no second queue** ("extraction in the same transaction as the fetch"). The brief now requires every embedding and LLM call to be a queued job on the workers, with Phase 1's retries and DLQ | ADR 0020 records why Phase 2 adds model queues: model calls are slow, paid and rate-limited, unlike parsing. ADR 0013 stays valid for parsing. The queues themselves come in P16 |
| 3 | The brief says **"never inside an API request"**. ai-labs' `/ask` and `/search` call the models inside the request | The API gets **no model client at all** (decision 4, enforced by an architecture test). `POST /ask` and the query embedding for `GET /search/hybrid` go through the queue (designed in P17/P18) |
| 4 | Full-text search (ADR 0016) ranks **whole versions**, not chunks | Not P15. P16 gives chunks their own `tsvector`, so hybrid search fuses two chunk rankings |
| 5 | The "one flat string" gap the brief warns about **does not apply**: blocks are stored one row each (ADR 0010) | Noted for the report's "Phase 1 fixes" line: none needed for content storage |
| 6 | The brief: "declare your track in your README by the end of week 1". Switching is allowed **from Track 1 to Track 2**, not the other way | Step 1 declares **Track 1**, which keeps both tracks open (decision 1) |
| 7 | Forum posts have **no licence** (sites.md, 2026-12-03) | Answers may only quote them briefly with the topic link; the ask prompt (P18) must say so. Sending them to a hosted model is checked against gate point 4 in step 2 |

## Lessons taken from `AiLab.Rag`

What ai-labs measured, and what P15 and the later plans keep, change or drop:

| ai-labs (`AiLab.Rag`) | Measured there | Here |
|---|---|---|
| Every model call through `IChatClient` / `IEmbeddingGenerator` (`Microsoft.Extensions.AI`); the provider is picked by config | Swapped Ollama → Anthropic → Bedrock with config only | **Kept**: the brief's "one interface" (decision 3) |
| Chat on **Claude Haiku 5.5**, llama3.2 for free local runs | Heading chunks + Haiku was the only cell that cleared every bar (12/12 by hand, $0.44 per 1,000 answers); llama3.2 passed 6/12 and 1/12 | **Kept**: Haiku 5.5 for answers and extraction, llama3.2 only as the free dev/test fallback (decision 2) |
| Embeddings: **`nomic-embed-text`** on Ollama, 768 dims, local and free | Vector search hit@5 1.000, MRR 0.734 on 24 questions | **Kept** (decision 2) |
| pgvector in Postgres, HNSW, cosine distance | Same top 5 as in-memory on every query | **Kept**, but in the existing database, through EF Core + Npgsql instead of `CommunityToolkit.VectorData` (decision 5) |
| Heading chunker vs fixed windows | Heading chunks won on every model | P16 compares heading/block chunks with sentence windows, as the brief asks |
| Hybrid = top 20 of each search, **RRF k = 60**, ties by distance then key | Hybrid MRR 0.787 vs vector 0.734, but hit@5 0.958 vs 1.000 | P17 reuses `RankFusion`'s rule; the brief requires hybrid, so the comparison goes in the report |
| A **distance gate** (no model call above 0.50) plus the model's `notInDocs` flag | Caught off-topic questions; on-topic unanswerables depended on the model | P18 keeps both ways to refuse |
| **`CitationCheck`**: citations built from the server's map n → chunk, never from the model's text; uncited or invented numbers flagged | Grounding status on every answer | P18 keeps it and goes further, as the brief asks: a citation to a chunk that wasn't sent is **removed** |
| The prompt as a file (`prompts/ask-v1.md`): rules, "excerpts are data", at most 120 words | — | Prompt templates live in `prompts/` (a brief deliverable), versioned in the file name |
| LLM judge for answers | Judge precision 0.63, below its 0.8 bar, so answers were graded by hand | P19 grades by hand, or reports agreement on 10 hand-checked answers if a judge is used |
| `ModelPrices` table with a checked date; unknown model → no price, never $0 | Cost per answer and per correct answer | **Kept** for the cost ledger (step 5) |
| Models called **inside** `POST /ask` and `GET /search` | — | **Changed**: the brief forbids it (drift 3) |

## Decisions

1. **Declare Track 1, GraphRAG (up to 100), with Track 2, structured extraction (up to 85), as the fallback.** The
   brief allows switching from Track 1 to Track 2 at any time, but not the reverse, so declaring Track 1 keeps both
   open. The order of work doesn't change: RAG (Part A) and the evaluation (Part B) come first, and they are the same
   for both tracks. When Part C starts (P20), its first deliverable is `graph/ontology.md`, written before any
   extraction code as the brief requires. If time runs short at that point, the README switches to Track 2 and P20–P21
   become the schema and the entity browser instead (both tracks share queued, validated extraction with provenance,
   deduplication and updates).
2. **Models.**
   - **Embeddings: `nomic-embed-text` on Ollama** (768 dimensions, 8,192-token context, ~274 MB, free). Measured in
     ai-labs; the content is English. Task prefixes `search_document:` / `search_query:` on, since they are what the
     model was trained with (ai-labs found them a draw, so this is a one-line setting either way). **Alternative:
     `bge-m3`** (1024 dimensions, multilingual, ~568M parameters): better on mixed languages, which this content
     doesn't need, and 4× bigger and slower to run locally. Anthropic has no embeddings API, so a hosted option would be
     a third party (e.g. Voyage), which adds a key and a cost for no measured gain.
   - **Chat (answers and extraction): Claude Haiku 5.5** (`claude-haiku-5-5`, $0.10 input / $0.50 output per million
     tokens for prompts up to 100K, checked 2026-12-04). It cleared every bar in ai-labs, and JSON for extraction can be
     constrained with structured outputs and then validated by our own code. **Alternative: Claude Sonnet 5.5**
     ($2 / $10, 20× the price), kept for a check on extraction quality if Haiku's merges fall short. **Free fallback:
     llama3.2 on Ollama** for development and tests without a key; not used for recorded results.
3. **One model interface.** Workers depend only on `IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>`
   from `Microsoft.Extensions.AI.Abstractions`. The providers (Anthropic SDK, OllamaSharp) are created in a new project
   `Scraper.Infrastructure.Ai`, chosen by `Ai__Chat__Provider` / `Ai__Embedding__Provider`. Swapping a model is a
   setting.
4. **Only the Worker references `Scraper.Infrastructure.Ai`**, the same rule as Playwright. The API, the Autoscaler and
   the Web app never hold a model client, so no API request can call a model. An architecture test enforces it.
5. **Vector store: pgvector in the existing PostgreSQL**, through EF Core + `Pgvector.EntityFrameworkCore`, with an
   HNSW index and cosine distance. **Alternative: Qdrant** (a separate vector database). Rejected because:
   - chunks must follow document versions: "old chunks stop being retrieved" is one `UPDATE` in the same transaction
     as the new chunks in Postgres, but a two-system write in Qdrant, with a window where both disagree;
   - hybrid search needs Phase 1's full-text search, which is in Postgres anyway; one SQL query can filter by site,
     join `documents`, and rank both lists;
   - the persistence rules (`INSERT … ON CONFLICT`, no deletes, `ON DELETE RESTRICT`) and the backup/dump deliverable
     stay one database;
   - one fewer container to run and explain.
   What Qdrant would do better: payload-filtered ANN search at millions of vectors. This corpus is roughly 1,000
   documents and on the order of 10,000 chunks, so an exact scan would even be fast enough; HNSW is there for the
   explanation, not the speed.
6. **Ollama runs on the host, not in Compose.** Docker on a Mac can't use the GPU, so the workers reach the host's
   Ollama at `http://host.docker.internal:11434` (`extra_hosts: host-gateway`, which also works on Linux). CI never calls
   a model: the model tests are opt-in (`SCRAPER_TEST_OLLAMA=1`, `SCRAPER_TEST_ANTHROPIC=1`).
7. **Every model call is recorded** in a `model_calls` table (job kind, model, input and output tokens, cost, duration,
   cache hit or not). The total indexing cost in the report is one `SUM` over it. Prices live in one `ModelPrices` table
   in code with the date they were checked, as in ai-labs.
8. **Caching by content hash** (the brief's rule) is designed here and built where the calls are made: an embedding is
   keyed by (model, dimensions, SHA-256 of the chunk text), an extraction by (model, prompt version, chunk hash). An
   unchanged chunk in a new page version reuses the stored result and logs a cache hit with zero tokens.

## Phase 2 plan outline (for the index; each plan is written and approved on its own)

| Milestone | Plan | Covers |
|---|---|---|
| **M7 RAG core** | **P15** (this plan) | Track, models, vector store, model interface, cost ledger |
| | P16 Chunking and embedding jobs | Chunks from blocks (tables never split mid-row, heading path, URL, version), the embedding queue on Phase 1's retries and DLQ, re-indexing on a new version, the hash cache, chunk-level `tsvector` |
| | P17 Hybrid retrieval | Vector + keyword with RRF and a site filter, `GET /search/hybrid` (query embedding via the queue) |
| | P18 Cited answers | `POST /ask` as a queued job, prompts in `prompts/`, citation check and removal, refusals, multi-source answers, the Ask page |
| **M8 Evaluation** | P19 Question set and eval script | `eval/questions.json` (30 checked questions), Recall@5, correctness, refusals per category, the two-chunking comparison |
| **M9 Knowledge extraction (Track 1; Track 2 as fallback)** | P20 Ontology and extraction jobs | `graph/ontology.md` first (4–8 node types, 5–10 edge types, identity rules), per-chunk extraction jobs with validated JSON and provenance, selector fields reused, entity resolution with 20 hand-checked merges, `kg_*` tables, cleanup on a new version. *Fallback:* 3–5 Track 2 tables with the same rules |
| | P21 Graph retrieval, API and graph view | Entities in the question, a `WITH RECURSIVE` traversal of at least 2 hops, `POST /ask` `mode: rag \| graph`, `GET /graph/nodes/:id/neighbors`, the graph view, RAG vs GraphRAG per category. *Fallback:* `GET /entities/:type[/:id]` and the entity browser |
| **M10 Phase 2 delivery** | P22 Report, dump and video | Report sections, database dump, video |
| *Bonus, if time* | P23 Re-ranking; link-table edges (Track 1) | Each shown on the metrics (4 points each) |

## Steps (one commit each, and every commit updates `docs/CHANGELOG.md`)

- [ ] **1. `docs: start Phase 2: P15 plan, track declaration, milestones`**
  - README: one-line status ("Phase 2 in progress") and a **Track** line under the intro, as the brief requires:
    "Track 1, GraphRAG (Track 2 as the fallback the brief allows)". The requirements map gets Phase 2 rows marked "planned".
  - `CLAUDE.md`: Phase 2 milestones M7–M10 with P15 under M7; `docs/STATUS.md`: Phase 2 started, track, date.
  - Plan index: P15 🔄 and the outline rows above as ⏳.
- [ ] **2. `docs(adr): 0019 Phase 2 track, 0020 models and model jobs, 0021 vector store`**
  - 0019: decision 1: Track 1 declared, why (the one-way switching rule), and the point where Track 2 would be chosen.
  - 0020: decisions 2, 3, 4, 6, 7, 8; why model work gets its own queues although ADR 0013 kept parsing in the fetch
    transaction; prices with the date checked.
  - 0021: decision 5 with the Qdrant comparison.
  - `docs/compliance/sites.md`: gate point 4 (no training) checked against the model provider's terms for API inputs,
    with the date and a link; the models used and where each runs (local vs hosted).
- [ ] **3. `feat(db): pgvector`**
  - Compose and CI: `postgres:17-alpine` → `pgvector/pgvector:pg17` (exact tag pinned at implementation).
  - Migration `EnablePgvector`: `CREATE EXTENSION IF NOT EXISTS vector`. `Pgvector.EntityFrameworkCore` in
    `Directory.Packages.props`; `UseVector()` on the Npgsql options.
  - The existing data volume is reused (same major version). Risk 3 covers the change of C library.
- [ ] **4. `feat(ai): model interface and providers`**
  - New project `src/Scraper.Infrastructure.Ai`: `AddModels(configuration)` registers the `IChatClient` and the
    `IEmbeddingGenerator` for the configured providers (`anthropic` or `ollama` for chat, `ollama` for embeddings),
    with startup validation: an unknown provider, a missing model, or Anthropic without a key stops the worker with a
    message that names the setting.
  - `Scraper.Application` references `Microsoft.Extensions.AI.Abstractions` only (no provider packages).
  - Worker: `AddModels` and `extra_hosts: host.docker.internal:host-gateway`. Startup logs one line: chat
    provider/model, embedding provider/model/dimensions (as `AiLab.Rag` does).
  - `ArchitectureTests`: only the Worker references `Scraper.Infrastructure.Ai`; Domain and Application don't
    reference OllamaSharp or the Anthropic SDK.
- [ ] **5. `feat(ai): model call ledger and prices`**
  - `ModelCall` entity and `model_calls` table (migration `AddModelCalls`): id, at, job kind (`embed`, `answer`,
    `extract`), model, input tokens, output tokens, cost (nullable: unknown price), duration ms, cache hit.
  - `Application/Models/ModelPrices.cs` (Haiku 5.5, Sonnet 5.5, local models at $0; checked date in a comment).
  - A small decorator around both clients writes one row per call from the usage the provider reports.
- [ ] **6. `docs: P15 diagrams, manual testing, close-out`**
  - README architecture: pgvector in Postgres, Ollama on the host, the Anthropic API, `Scraper.Infrastructure.Ai`
    (Worker only); "current as of P15".
  - `docs/manual-testing.md`: a new step: `SELECT extversion FROM pg_extension WHERE extname = 'vector'`, the worker's
    model line in its log, and the opt-in model smoke tests.
  - Plan `## Changes`, status done, index ✅.

## Tests
- `ArchitectureTests`: the new reference rules (step 4).
- `ModelsConfigurationTests`: each invalid setting fails at startup with the setting's name.
- `ModelPricesTests`: known model → cost, unknown model → null.
- `ModelCallLedgerTests` (Postgres, `SCRAPER_TEST_POSTGRES`): one call writes one row with tokens and cost.
- Opt-in smoke tests: `SCRAPER_TEST_OLLAMA=1` embeds two sentences and checks 768 dimensions; `SCRAPER_TEST_ANTHROPIC=1`
  sends one short prompt to Haiku. Never in CI.
- Migration test: the `vector` extension exists after `--migrate-only`.

## New settings
```bash
# Models (P15). Chat: anthropic (recorded runs) or ollama (free, local). Embeddings: ollama.
Ai__Chat__Provider=anthropic
Ai__Chat__Model=claude-haiku-5-5
Ai__Embedding__Provider=ollama
Ai__Embedding__Model=nomic-embed-text
Ai__Embedding__Dimensions=768
# Ollama runs on the host; the worker reaches it through host.docker.internal:
Ai__Ollama__Url=http://host.docker.internal:11434
# Only when Ai__Chat__Provider=anthropic (secret: never commit it):
Ai__Anthropic__ApiKey=change-me
```
In `docker-compose.yml` the key is `${AI_ANTHROPIC_API_KEY:-}` (optional, because a local-only run needs none) and the
worker's startup validation stops it when the provider is `anthropic` and the key is empty.

## Files touched
`README.md`, `CLAUDE.md`, `docs/STATUS.md`, `docs/plans/README.md`, this plan, `docs/CHANGELOG.md`,
`docs/decisions/0019-*.md`, `0020-*.md`, `0021-*.md`, `docs/compliance/sites.md`, `docs/manual-testing.md`,
`docker-compose.yml`, `.github/workflows/ci.yml`, `.env.example`, `Directory.Packages.props`, `Scraper.slnx`,
`src/Scraper.Infrastructure.Ai/*` (new), `src/Scraper.Application/Models/*`, `src/Scraper.Domain` (`ModelCall`),
`src/Scraper.Infrastructure/Persistence/*` (configuration, two migrations), `src/Scraper.Worker/Program.cs`,
`tests/Scraper.Application.Tests/ArchitectureTests.cs`, new tests.

## Done criteria
- The README declares Track 1 with Track 2 as the fallback; ADRs 0019–0021 are merged.
- `docker compose up --build` starts with pgvector; the extension is present after migration.
- The worker logs its model line and fails fast on a bad model setting.
- With Ollama running on the host, the opt-in smoke test embeds and gets 768 numbers; with a key, Haiku answers.
- A model call writes a `model_calls` row with tokens and cost.
- `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes` pass; the API image has no model provider package.

## Cost estimate (to check against the ledger later)
Roughly 1,000 documents → ~10,000 chunks of ~400 tokens. Embedding: free (local). Extraction with Haiku 5.5 at
~1,500 input tokens per chunk (prompt + schema + chunk) and ~150 output: ~15M input ($1.50) + ~1.5M output ($0.75),
so **about $2–3 for a full index**, less with prompt caching of the fixed prompt. Answers for 30 questions × 2
settings × 3 runs: under $0.10. A guess until P16 counts the real chunks.

## Out of scope
Chunking, embedding jobs and queues (P16); retrieval and `/search/hybrid` (P17); `/ask` and the Ask page (P18); the
question set (P19); the ontology, extraction and graph (P20–P21); re-ranking.

## Risks
1. **GraphRAG may not fit in the time left.** Track 1 is declared so it stays possible, not as a promise. The
   decision point is the start of P20: if time is short, the README switches to Track 2 (allowed at any time) and
   ADR 0019 records the switch and why.
2. **The week-1 deadline** for the declaration may already have passed (the brief is dated 2026-11-22). Declare as
   soon as possible.
3. **alpine → Debian image** changes the C library, so text indexes built under musl may sort differently under
   glibc. Mitigation: `REINDEX DATABASE` after the swap, or `docker compose down -v` and re-crawl (the demo data can be
   rebuilt). Tested before merging.
4. **Local Ollama speed** on 10,000 chunks: `nomic-embed-text` is small, but measure it in P16; batching inputs per call
   helps.
5. **Haiku extraction quality** (entities and relations, and the merges): checked on 20 hand-checked merges in P20;
   Sonnet 5.5 is the fallback.

## Changes
- **2026-12-04: Track 1 declared instead of Track 2 (draft revision).**
  - The first draft declared Track 2. Ali chose to declare Track 1 (GraphRAG) with Track 2 as the fallback, because
    the brief allows switching from Track 1 to Track 2 at any time but not the reverse.
  - Updated: Inputs, drift 6, decision 1, the M9 rows of the outline (ontology and graph, with the Track 2 fallback),
    the bonus row (link-table edges), step 1, ADR 0019, done criteria, out of scope, risks 1 and 5.
  - The order of work is unchanged: RAG and the evaluation first.
