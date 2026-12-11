# ADR 0019: Phase 2 scope: plain RAG only

**Status:** Accepted (2026-12-07, P15a).

## Context
Phase 2 adds retrieval-augmented generation (RAG) over the crawled content. Here is how the brief grades it, as the
user gave it:
- **Parts A and B (RAG):** 70 points.
- **Part C**, a choice of one track:
  - **Track 1, GraphRAG:** 30 points, graded over 100.
  - **Track 2, structured extraction:** 15 points. A Track 2 submission is graded over 85, so it can still earn full
    marks.

Phase 1 left the content ready for RAG: structured blocks, links, versions, concepts, and a compliance gate per site
(ADR 0010, ADR 0014, `docs/compliance/sites.md`). The project is individual, and every choice has to be defensible in
the report and the video.

## Decision
**Plain RAG only: Parts A and B, no Part C track.**
- **In scope:** chunking, embeddings, hybrid search (`GET /search/hybrid`), answers with citations (`POST /ask`), the
  Ask page in the web UI, an evaluation, the report, a data dump and the video.
- **Out of scope:** GraphRAG (Track 1) and structured extraction (Track 2).

**What it costs.** Without Part C the best possible grade is 70:
- **compared with Track 2:** 70/85, about 82 %. That's 15 of 85 points (about 18 %) given up;
- **compared with Track 1:** 70/100. That's 30 points given up.

Track 2 would have been the cheapest way to full marks.

**Why: time.** A RAG pipeline done properly already fills the remaining time: hybrid search, citations with
licences, a cost cap, prompt-injection checks and an evaluation. Either Part C track would add its own extraction, its
own storage and queries, and its own evaluation. The project's rule is to keep it simple, defensible, and limited to
what is asked; a working, measured RAG beats a broad but shallow one.

**Plans and milestones** (every PR stays under about 1,000 changed lines):

| Milestone | Plan | What |
|---|---|---|
| **M7 RAG core** | P15a | These decisions (docs) |
| | P15b | pgvector and model plumbing (Ollama, the Claude client, model jobs, cost ledger) |
| | P15c | Live re-crawl of the three sites |
| | P16a | Chunking |
| | P16b | Embedding jobs |
| | P17 | Hybrid search |
| | P18a | `POST /ask` |
| | P18b | Ask page |
| **M8 Evaluation** | P19 | Evaluation |
| **M9 Phase 2 delivery** | P20 | Report, data dump and video |
| | P21 | Re-ranking (bonus) |

*Updated 2026-12-11: this plan list is fixed; a plan too big for one PR is split into PRs of the same plan, never a new
number. The model jobs listed under P15b were built later: index jobs in P16b, query-time request-reply in P17.*

**Security and responsible AI**, and where each item is built:

| Item | Plan |
|---|---|
| Author handles kept out of chunk text (metadata only); emails masked | P16a |
| Scraped excerpts treated as untrusted data in the prompt; no tools on the answer call | P18a |
| A rate limit on `/ask` and a daily cost cap | P18a |
| Three prompt-injection checks | P19 |
| A responsible AI and governance section in the report | P20 |

## Rejected alternatives
| Decision | Rejected alternative |
|---|---|
| No Part C | **Track 1, GraphRAG:** entity and relation extraction, graph storage and graph queries, plus their evaluation. Worth the most points, and by far the most work. |
| No Part C | **Track 2, structured extraction:** LLM extraction into schemas, with its own accuracy evaluation. Cheaper, but it would also reopen ADR 0013's rule that extraction uses selectors and rules only (no AI extraction). |

## Consequences
- **Concepts** (ADR 0014) are not a graph. At most they become retrieval metadata, a filter or a boost; P17 decides
  which.
- **ADR 0013 still holds:** documents are extracted by rules only. Models only embed and answer (ADR 0020).
- **Reopening the scope:** if time frees up later, Part C needs a new ADR that supersedes this one.
- **Models and model jobs:** ADR 0020. **Vector store:** ADR 0021.
