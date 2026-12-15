# Project status

*Updated 2026-12-15.*

**Phase 1 is complete.** All 14 plans (P1–P14) are done and merged, and `main` is tagged `phase-1` (2026-12-03).
**Phase 2**, retrieval-augmented generation (RAG) over the crawled content, is in progress (milestones M7–M9, plans
P15a–P21). M7 (RAG core, P15a–P18b) and M8 (the evaluation, P19) are complete (2026-12-12). M9's required plan, P20, is
done (2026-12-15): the report, the database dump ([GitHub Release `p20-data-dump`](https://github.com/alihammoud17/web-scraper/releases/tag/p20-data-dump)) and both videos are
published; only the bonus P21 is left. Its decisions are recorded:
- **Scope:** plain RAG only, no Part C track ([ADR 0019](decisions/0019-phase-2-scope.md)).
- **Models and model jobs:** [ADR 0020](decisions/0020-models-and-model-jobs.md).
- **Vector store:** pgvector ([ADR 0021](decisions/0021-vector-store.md)).
- **Compliance:** all three sites were re-checked before Phase 2 (2026-12-07).
- **Videos:** one per phase. Phase 1 (9:27): [GitHub Release `phase-1-video`](https://github.com/alihammoud17/web-scraper/releases/tag/phase-1-video); Phase 2 (7:10):
  [GitHub Release `phase-2-video`](https://github.com/alihammoud17/web-scraper/releases/tag/phase-2-video). Scripts: [`report/video-script.md`](report/video-script.md) (Phase 1) and
  [`report/video-script-phase-2.md`](report/video-script-phase-2.md) (Phase 2).

## What is done

| Area | What works | Plans | Decisions |
|---|---|---|---|
| Distributed crawl | Stateless workers take URLs from a RabbitMQ work queue. Shared state lives in Redis (rate limits, seen URLs, page budgets, robots.txt cache), and results go to PostgreSQL. Adding a worker is one command | P2–P5 | ADRs 0001–0004 |
| Politeness | robots.txt, one rate limit per site shared by every worker, a User-Agent with a contact address, retries with backoff | P4 | ADR 0011 |
| Fault tolerance | A task is acknowledged only after its database transaction commits, and every write is idempotent. Delayed retry queues handle temporary failures, and a dead-letter queue (retryable from the API and the UI) holds tasks that failed for good. Scripted demos cover a killed worker, a timeout, a 429 and a permanent failure | P5 | ADR 0012 |
| Three real sites | jenkins.io over plain HTTP. Artifact Hub in a headless Chromium (Playwright, worker only). The Jenkins community forum, whose listing pages don't count as depth, so one crawl reaches 600 pages | P8, P9 | ADRs 0005, 0014, 0015 |
| Content pipeline | Each page is cleaned, extracted with CSS selectors into structured blocks (headings, paragraphs, lists, tables, code) and validated. It is stored as a versioned document with shared concepts (plugins, tools). Volatile counters go into separate metrics snapshots, outside the content hash. Removed pages are marked, never deleted | P3, P7 | ADRs 0009, 0010, 0013 |
| API | The brief's endpoints at their exact paths, behind JWT roles (`admin`, `viewer`; only `/health` is public): crawls (start, list, follow, stop), raw pages, documents and versions, the dead-letter queue, and weighted full-text search with snippets | P10 | ADRs 0008, 0016 |
| Web UI | Next.js. The API token stays on the UI's server, in an encrypted cookie. A live dashboard (crawls, queue, health, dead letters, start and stop for admins), search with highlighted snippets, and document pages with code, tables, metrics and a diff between versions | P11 | ADR 0017 (supersedes 0006) |
| Benchmark | 1, 2 and 4 workers, 5 rounds each, timed from the database: 37.3 s → 17.8 s → 8.7 s for 585 pages (4.3× with 4 workers). A politeness run proves the shared rate limit holds | P12 | none |
| Sample data | 100+ cleaned documents per site as JSON, with licence notices. Content without a licence is exported as metadata and links only | P12 | none |
| Report | [`report/report.pdf`](report/report.pdf), built from Markdown and Mermaid by `scripts/build-report.sh`. Appendix A maps every requirement of the brief to its evidence | P13 | none |
| Bonus: autoscaling | An autoscaler container keeps 2–4 workers running based on the work queue's length. It scales out at once, scales in after a delay, and shows on the dashboard | P14 | ADR 0018 |
| Phase 2 decisions | Plain RAG only, with no Part C track. Every model call runs on a worker as a queued job, with a cost ledger and an embedding cache. Vectors go in pgvector in the existing PostgreSQL. The three sites and the model providers' terms were re-checked against the compliance gate (2026-12-07) | P15a | ADRs 0019–0021 |
| Phase 2 plumbing | PostgreSQL with pgvector. The worker's model clients: Claude Haiku 5.5 for answers and `nomic-embed-text` on Ollama (in Compose, on the CPU) for embeddings, checked at startup. The `model_calls` cost ledger records every call. The first model calls are P16b's embedding jobs | P15b | ADRs 0020, 0021 |
| Chunking | Every new version is cut into chunks in the same transaction, by two chunkers (by heading path, the default; and sentence windows for the evaluation). Tables split only between rows; forum handles are metadata, never chunk text; emails are masked. Retrieval reads the `current_chunks` view. Versions stored before P16a get their chunks from `worker --reindex` (P16b) | P16a (PRs #24, #25) | ADR 0019 |
| Embeddings | Each new version's chunks are embedded by a queued index job after the commit (`nomic-embed-text` on Ollama), on its own queue with the crawl queue's retry rules. Vectors in pgvector (HNSW, cosine), cached by (model, chunk hash), every call in `model_calls`. `worker --reindex` indexes the versions stored before. An index job that gives up is a `/dlq` row (kind `Index`), retried from the API or the dashboard. Chunks carry a generated full-text vector (GIN) for hybrid search | P16b (PRs #28–#31) | ADRs 0020, 0021 |
| Hybrid search | `GET /search/hybrid`: keyword and vector rankings over the chunks of current versions, fused by reciprocal rank (k = 60), with a site filter. The question is embedded on a worker by RabbitMQ request-reply (the API never calls a model); without a reply in time the search is keyword only, marked degraded, and a failed query job is a `/dlq` row (kind `Query`) | P17 (PRs #33, #34, #35) | ADRs 0016, 0020, 0021 |
| Cited answers | `POST /ask`: a worker retrieves excerpts from licensed documents only (`document_licences`: CC BY-SA 4.0 for jenkins.io, the package's or its repository's licence for Artifact Hub, short quotes only for the forum), refuses without a model call when none is close (distance gate), and makes one chat call (Claude Haiku 5.5, no tools or thinking) over excerpts marked as untrusted. The server checks every citation (status `grounded`, `unverified` or `refused`) and cites the URL and licence from the database. A per-user rate limit (5 a minute) and a daily cost cap (from `model_calls`) answer 429. About 2 s and $0.0006 per answer | P18a (PRs #37, #38, #39) | ADR 0020 |
| Ask page | `/ask` in the web UI: a question and a site filter, sent by a Server Action (no paid call in a reloadable URL). The answer's status and reason, an "AI-generated, may be wrong" notice, `[n]` links to the cited sources' URLs from the API, the numbered sources with snippet and licence, and a "not covered" state. The answer is rendered as text, never as HTML | P18b (PR #54) | ADR 0017 |
| Evaluation | 30 questions in five categories, each checked against its stored page, and 8 safety checks (3 injections planted in pages, 3 typed, 2 off-topic), asked through `/search/hybrid` and `POST /ask` by `scripts/eval-ask.py` and graded by hand. Recall@5 with the default chunker 1.00 on single-fact, multi-source and listing questions, 0.69 on multi-hop (sentence windows lower everywhere). Haiku 5.5: 22 of 26 answerable correct, no unsupported claim, all 4 unanswerable declined, 8 of 8 safety checks passed, 1.25 s p50, $0.017 for 30 answers. The local `qwen3.5:4b-q4_K_M` (host Ollama): 21 of 26, 5 answers with an unsupported claim, 4 of 4 declined, 8 of 8 safety, 4.3 s p50, $0. Results: [`eval/results/comparison.md`](../eval/results/comparison.md) | P19 (PRs #56, #57, #58) | ADR 0020 |
| Phase 2 report | [`report/report.pdf`](report/report.pdf) now covers both phases. Phase 2 adds §8–§13: scope, architecture (with a sequence diagram from a URL to a cited answer), the chunking comparison, models and cost ($0.032 for all of Phase 2's paid calls), the evaluation with three failures examined, and responsible AI and governance (Microsoft's principles and the OWASP LLM Top 10). Appendix A has the Phase 2 rows | P20 | ADRs 0019–0022 |
| Database dump | `scripts/dump-db.sh` copies the database, removes the forum's and the unlicensed packages' text, raw pages, headers and password hashes (the `document_licences` rule), leaves out the embeddings, checks the result and restores the file into a scratch database: PASS, 7.5 MB ([`report/evidence/dump-db.txt`](report/evidence/dump-db.txt)). The file goes to a GitHub Release, and [`../data/dump/README.md`](../data/dump/README.md) holds its SHA-256 and how to restore it | P20 | none |
| Phase 2 video script | [`report/video-script-phase-2.md`](report/video-script-phase-2.md): 10 minutes, from the pipeline through cited, multi-source and multi-hop answers, refusals, a changed page that changes the answer (run on 2026-12-13), the evaluation and responsible AI | P20 | none |
| Live re-crawl | The three sites re-crawled on the Phase 2 stack (2026-12-09), every check passing: the content P16a chunked and P16b embedded. Counts below. Artifact Hub's new robots.txt rule (its view counter) is blocked in the worker's browser | P15c | none |

**Live re-crawl, 2026-12-09** (`scripts/demo-live-sites.sh`, 4 workers, fresh database), next to P12's crawl of 2026-12-02:

| Site | Pages | Documents | Versions | Blocks | P12 |
|---|---|---|---|---|---|
| jenkins.io | 300 | 214 | 214 | 21,362 | 300 pages, 182 documents, 21,752 blocks |
| Artifact Hub | 146 | 136 | 136 | 2,917 | 136 documents, 2,753 blocks |
| Forum | 600 (48 listings) | 552 | 552 | 9,269 | 600 pages, 552 documents, 10,284 blocks |
| Run time | | | | | 36.5 min, the same as P12 |

Where each requirement is proven: the [requirements map](../README.md#requirements-map) in the README and Appendix A of
the report. How to check each feature by hand: [`manual-testing.md`](manual-testing.md).

## What is not done yet

- **Phase 2 (RAG):**
  - **To do:** re-ranking, an optional bonus (P21). Everything the brief requires for Phase 2 is done.
  - **Which sites:** only those that pass the Phase 2 compliance gate in [`compliance/sites.md`](compliance/sites.md)
    feed it.
  - **Plans:** [`plans/README.md`](plans/README.md).
- **Known limitations** (one slow site can hold up the others, a single RabbitMQ node, browser workers not
  benchmarked, among others) are listed in the report's "Limitations and next steps". What became of each Phase 1
  limitation, and why the open ones stay open: [`phase-1-gaps.md`](phase-1-gaps.md).

## Where the history is

- [`plans/README.md`](plans/README.md): every plan, its status, and what changed during implementation.
- [`decisions/`](decisions/): architecture decision records, 0001–0022.
- [`CHANGELOG.md`](CHANGELOG.md): every notable change, newest first.
