# P15a: Phase 2 decisions

- **Date:** 2026-12-07
- **Milestone:** M7 RAG core
- **Branch:** `p15a-phase-2-decisions` (from `main` at `e961795`); one PR, docs only (estimated ~650 changed lines)
- **Goal:** Write the Phase 2 decisions down (scope, models and model jobs, vector store, compliance re-check, rules and
  milestones), so every later plan (P15b–P21) cites an ADR instead of arguing again.
- **Status:** done (PR #19, merged 2026-12-07)
- **Approval:** approved in plan mode (2026-12-07)

## Context
Phase 1 is closed (tag `phase-1`). The decisions changed in the planning chat: the scope is plain RAG only (no Part C),
and security and responsible-AI items were added. The repo sync on 2026-12-07 found:
- nothing from an old P15 exists (no plan, no ADR 0019, no branch, no code);
- one stale "RAG / GraphRAG" line in `sites.md:26`;
- ADR 0014 still says forum posts are "CC BY 3.0 under the LF terms", although `sites.md` has treated them as
  unlicensed since 2026-12-03;
- the plan-naming rule has no room for letter suffixes (P15a, P15b, …).

P15a changes no code, no compose file and no settings.

## Steps

- [x] **1. ADR 0019: Phase 2 scope** (`docs/decisions/0019-phase-2-scope.md`, ~60 lines)
  - [x] **Decision:** plain RAG only, meaning Parts A and B: chunking, embeddings, `GET /search/hybrid`, `POST /ask`
    with citations, the Ask page, evaluation, the report and the video. **No Part C track:** no GraphRAG (Track 1), no
    structured extraction (Track 2).
  - [x] **What it costs (from the brief, as the user gave it):** Parts A + B are worth 70 points. Track 1 adds 30
    (graded over 100). Track 2 adds 15, and a Track 2 submission is graded over 85, so it can still earn full marks
    (85/85). Without Part C the best possible grade is 70:
    - 70/85 (about 82 %) against Track 2: 15 of 85 points (about 18 %) given up;
    - 70/100 (70 %) against Track 1: 30 points given up.

    The cheapest way to reach full marks would have been Track 2. The ADR states that plainly.
  - [x] **Why:** time. Graph building or schema extraction over three sites, plus its own evaluation, wouldn't fit
    next to a RAG pipeline that is done properly (hybrid search, a cost cap, injection checks, evaluation). The
    project's rule is "defensible, simple, nothing that wasn't asked".
  - [x] **Rejected:** Track 1 (entity and relation extraction plus graph storage and graph queries: the most work);
    Track 2 (LLM extraction into schemas, which also reopens ADR 0013's "no AI extraction" rule).
  - [x] **Consequences:**
    - Concepts (ADR 0014) stay retrieval metadata at most (a filter or a boost, decided in P17). They are not a graph.
    - The plan list P15a–P21 and milestones M7–M9 (table in the ADR). P15c is the live re-crawl.
    - Every PR stays under about 1,000 changed lines.
    - The security and responsible-AI items, each with the plan that delivers it:
      - P16a: author handles out of chunk text, emails masked;
      - P18a: excerpts marked as untrusted in the prompt, no tools on the answer call, a `/ask` rate limit and a daily
        cost cap;
      - P19: three prompt-injection checks;
      - P20: a responsible-AI and governance section in the report.
- [x] **2. ADR 0020: Models and model jobs** (`docs/decisions/0020-models-and-model-jobs.md`, ~130 lines)
  - [x] **Models:**

    | Role | Choice | Alternative |
    |---|---|---|
    | Embeddings | `nomic-embed-text` on Ollama (local, free, 768 dimensions) | `bge-m3` |
    | Chat | Claude Haiku 5.5 `claude-haiku-5-5` | Claude Sonnet 5.5 |
    | Free development fallback | `llama3.2` on Ollama | none |

    Prices are re-checked on the official pricing page on the day the ADR is written, and that date is recorded. The
    cached table (2026-11-03) gives Haiku 5.5 at $0.10 input / $0.50 output per million tokens (prompts up to 100K
    tokens; $0.50 / $2.50 above that), and Sonnet 5.5 at $2 / $10. Ollama models cost $0.
  - [x] **Ports:** `IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>` from
    `Microsoft.Extensions.AI.Abstractions`, used in Application. This is the one abstractions package Application may
    reference; the ArchitectureTests rule is updated in P15b.
  - [x] **Providers:** a new `Scraper.Infrastructure.Ai` project, referenced by the Worker only, the same rule as
    `Infrastructure.Browser`. The API and the Autoscaler never get a model client or an API key.
  - [x] **Every model call is a queued job on a worker, query time included.**
    - Indexing: embedding jobs (P16b).
    - Query time: `/search/hybrid` (embeds the query) and `/ask` (embeds the query, then calls the chat model) use
      RabbitMQ request-reply: a reply-to queue, a correlation id and a timeout. A timeout gives 504 for `/ask`, and
      keyword-only results flagged as degraded for `/search/hybrid`.
    - Rejected: the API calling models directly (the key and the provider would live in the API image, and there
      would be no shared rate limit or ledger), and 202 + polling (a second endpoint and stored state for something
      that takes seconds).
  - [x] **Refines ADR 0013:** parsing stays inside the fetch transaction (fast, free, deterministic). Model calls are
    slow, paid and rate-limited, so they never run inside it: they run as their own jobs with their own retries and
    DLQ. "No AI extraction" still holds: models only embed and answer, they never extract fields.
  - [x] **Cost ledger:** a `model_calls` table with model, purpose (embed, ask), input and output tokens, cost,
    latency, status and time. The daily cost cap for `/ask` reads from it (P18a).
  - [x] **Cache:** embeddings are keyed by (model, content hash of the chunk text). The same text is never embedded
    twice, across versions and re-crawls.
  - [x] **Consequences:**
    - Settings arrive with P15b: the Ollama URL, the Anthropic key (Worker only, `${VAR:?missing}`), model names, and
      the `/ask` limits.
    - Workers need Ollama in compose.
- [x] **3. ADR 0021: Vector store** (`docs/decisions/0021-vector-store.md`, ~50 lines)
  - [x] **Decision:** pgvector in the existing PostgreSQL 17, with an HNSW index and cosine distance.
    - One database and one backup.
    - Chunks join `document_versions`, sites and licences in SQL.
    - Hybrid search combines `tsvector` (ADR 0016) and vector scores in one query.
    - Writes stay `INSERT … ON CONFLICT` (ADR 0010).
  - [x] **Rejected:** Qdrant (a second store to keep in step with PostgreSQL, a second container, a cross-store
    "hybrid", no transactions with the version rows).
  - [x] **Consequences:** the PostgreSQL image becomes a pgvector build in P15b; a vector column with a fixed 768
    dimensions, so changing the embedding model means a migration and re-embedding.
- [x] **4. ADR 0014: a dated note** (~4 lines). Below the status line: *"Updated 2026-12-07 (P15a): forum posts are
  treated as **unlicensed**. The LF Terms of Use don't cover the forum, and no licence is stated
  (`docs/compliance/sites.md`, decision of 2026-12-03). The 'CC BY 3.0' in the table below is superseded: the public
  export carries metadata and links only, and Phase 2 quotes posts briefly with a link."* The original text stays as
  it is, following the existing ADR 0013 "Updated" pattern.
- [x] **5. `docs/compliance/sites.md` re-check** (~40 lines changed)
  - [x] **Read in full:**
    - jenkins.io: `/robots.txt` and the content licence in `jenkins-infra/jenkins.io` `LICENSE.adoc`;
    - the LF Terms of Use;
    - Artifact Hub: `/robots.txt` and the banner (the `artifacthub:motd` meta tag). This is a browser check, not
      during an announced maintenance window;
    - the forum: `/robots.txt`, compared with the fixture, and `/tos` → the Code of Conduct.

    Each one is a single manual request with our User-Agent. The forum's `/u/` pages and its JSON API stay untouched.
  - [x] Add a dated line "Re-checked 2026-12-07 (P15a)" with what changed, or "unchanged", and links.
  - [x] **Gate:**
    - `sites.md:26` "RAG / GraphRAG" → "RAG".
    - **Point 4** (never train or fine-tune): checked against the model providers' terms, with links and dates.
      - Anthropic's Commercial Terms: whether API inputs and outputs are used for training (quote the clause).
      - Ollama runs locally, so nothing leaves the machine. Record the model licences: `nomic-embed-text`
        (Apache-2.0) and `llama3.2` (Llama 3.2 Community License and its acceptable-use policy).
    - **Point 5** (personal data): handles stay in metadata, never in chunk text, and emails are masked (P16a).
  - [x] If any site now fails the gate, stop and report before going on.
- [x] **6. `CLAUDE.md`** (~30 lines changed)
  - [x] **Project line:** "Phase 1 complete; Phase 2 (plain RAG, no Part C) in progress".
  - [x] **A new section "Phase 2 rules"** (8–10 lines), placed after "Phase 2 requirement":
    1. RAG only: no GraphRAG, no structured extraction (ADR 0019).
    2. Embeddings `nomic-embed-text` (Ollama); chat `claude-haiku-5-5`; `llama3.2` as the development fallback
       (ADR 0020).
    3. `Microsoft.Extensions.AI` ports in Application; providers in `Scraper.Infrastructure.Ai`, Worker only.
    4. Every model call is a queued job on a worker; query time uses RabbitMQ request-reply with a timeout.
    5. Every call is written to `model_calls`; embeddings are cached by content hash.
    6. pgvector in the existing PostgreSQL (ADR 0021).
    7. Chunks: no author handles in the text, emails masked; only gate-passing sites.
    8. `/ask`: excerpts marked as untrusted data, no tools on the answer call, a rate limit and a daily cost cap.
    9. Every PR stays under about 1,000 changed lines.
  - [x] **Milestones:** add M7 RAG core (P15a, P15b, P15c, P16a, P16b, P17, P18a, P18b), M8 Evaluation (P19), M9
    Phase 2 delivery (P20, P21 bonus), with P15a ticked when it merges.
  - [x] **Plan naming:** allow a letter suffix (`pNa`).
  - [x] **The ADR range:** 0001–0021.
- [x] **7. README, STATUS, plans index, CHANGELOG** (~60 lines changed)
  - [x] **README:**
    - the one-line status: "Phase 1 complete (tag `phase-1`); Phase 2 (RAG) in progress";
    - a scope line: "Phase 2: RAG only, no Part C track (ADR 0019)".

    No plan numbers, per the README rule.
  - [x] **`docs/STATUS.md`:**
    - the date;
    - "Phase 2 in progress: decisions recorded (ADRs 0019–0021)";
    - the "not done" list (P15b–P21);
    - the ADR range 0001–0021.
  - [x] **`docs/plans/README.md`:**
    - the naming rule with a letter suffix;
    - a "Phase 2" note;
    - index rows: M7 (P15a, P15b pgvector & model plumbing, P15c live re-crawl, P16a chunking, P16b embedding jobs,
      P17 hybrid search, P18a `POST /ask`, P18b Ask page), M8 (P19 evaluation), M9 (P20 report, dump & video,
      P21 re-ranking, bonus). P15a is 🔄 then ✅, the rest ⏳.
  - [x] **`docs/CHANGELOG.md`:** under `[Unreleased]` → Added: ADRs 0019–0021, the P15a plan, the Phase 2 rules.
    Changed: ADR 0014 note, `sites.md` re-check and gate, CLAUDE.md, README, STATUS, plans index.
- [x] **8. Save the plan** as `docs/plans/2026-12-07-p15a-phase-2-decisions.md` with the header `Milestone: M7 RAG core`
  (this file). Its `## Changes` section records any deviations during implementation.

## Size check
- ADRs 0019–0021: ~240 lines
- ADR 0014 note: ~4
- `sites.md`: ~40
- `CLAUDE.md`: ~30
- README, STATUS, plans index, CHANGELOG: ~60
- This plan file: ~200

**Total: about 575–700 lines**, under 1,000. No split is needed.

## Tests
No automated tests: the plan is docs only. The approved plan's verification checks are manual or shell checks:
- `git diff --stat main` touches only `docs/**`, `CLAUDE.md` and `README.md`; the total is under about 1,000 lines
  (steps 1–7).
- `grep -rniE "graphrag|track ?[12]" docs CLAUDE.md README.md` matches only ADR 0019, where it is rejected (steps 1, 5).
- The ADR links resolve: 0019 ↔ 0020 ↔ 0021, 0013, 0014, 0016, 0010 (steps 1–4).
- No plan numbers appear in the README except the architecture's "current as of P14" line (step 7).
- `sites.md` has the new dated re-check, each with a link. Gate point 4 cites the provider's clause (step 5).
- CI (docs only) passes, and `dotnet build` and the tests are untouched (all steps).

## Decisions & trade-offs
- **Plain RAG only (ADR 0019):** a ceiling of 70 (about 82 % of the 85 that Track 2 could have earned in full) buys the
  time to do RAG properly.
- **Model calls as worker jobs, query time included (ADR 0020):** keeps keys and providers out of the API image, and
  gives one shared rate limit and one cost ledger. The trade-off is a request-reply round trip with a timeout.
- **pgvector (ADR 0021):** one store and SQL joins with versions and licences. The trade-off is fixed 768 dimensions:
  a model change means a migration and re-embedding.
- **The live re-crawl is P15c,** its own small plan in M7 (the user's choice).
- **ADR 0014 gets a dated note,** not a rewrite (the ADR 0013 "Updated" pattern).

## Alternatives considered
- **Part C Track 1 (GraphRAG):** entity and relation extraction plus graph storage and graph queries; the most work.
- **Part C Track 2 (structured extraction):** LLM extraction into schemas; reopens ADR 0013's "no AI extraction".
- **The API calling models directly:** puts the key and provider in the API image; no shared rate limit or ledger.
- **202 + polling:** a second endpoint and stored state for something that takes seconds.
- **Qdrant:** a second store and container, a cross-store "hybrid", no transactions with the version rows.
- **Folding the live re-crawl into P15b or P16a:** harder to keep each PR under ~1,000 lines.

## Out of scope
Code, packages, `.env.example`, compose, migrations, diagrams. The README's architecture diagram stays "current as of
P14": P15a adds no component. Settings, the `Scraper.Infrastructure.Ai` project and the architecture-test rule come
with P15b, and ADR 0020 says so.

## Changes
- **2026-12-07: Part C cost settled.**
  - The user confirmed that a Track 2 submission is graded over 85, so it can earn full marks. Step 1's cost now reads:
    "the best grade without Part C is 70: 70/85, about 82 %, so 15 of 85 points (about 18 %) given up compared with
    Track 2; 30 given up compared with Track 1". The open point is closed. The scope decision itself is unchanged.
- **2026-12-07: Implemented (steps 1–7).**
  - **Compliance re-check, all unchanged:**
    - **robots.txt:** one `curl` each with our User-Agent. jenkins.io 404; Artifact Hub 200 HTML with no rules; the
      forum byte-identical to the fixture.
    - **Artifact Hub's banner:** "info", a KubeCon notice.
    - **The forum's `/tos`:** still a 302 to the Code of Conduct.
    - **Pages read in full:** jenkins.io `LICENSE.adoc` and the LF Terms of Use ("Revised November 16, 2020", no
      scraping or AI clause).
  - **Gate point 4, checked against the providers' terms:**
    - **Anthropic:** Commercial Terms (effective Jun 17, 2025), §B: "Anthropic may not train models on Customer
      Content from Services".
    - **Licences:** Ollama's library pages show none, so they were read at the source:
      - `nomic-embed-text` v1.5: Apache-2.0, from its Hugging Face card;
      - `llama3.2`: the Llama 3.2 Community License. Its EU restriction (in the use policy) covers only the multimodal
        models;
      - `bge-m3`: MIT, 1024 dimensions, now in ADR 0020's alternative column.
  - **Prices** read on the pricing page on 2026-12-07. They match the planned figures; the cache-read prices were
    added to ADR 0020.
  - **Added to ADR 0020 beyond the plan's bullets** (one line each, from the pre-start review):
    - `nomic-embed-text` needs task prefixes (`search_document:` / `search_query:`);
    - Ollama serves it with a 2K-token window, which P16a's chunk size must respect;
    - Ollama runs on the CPU under Colima.
  - **ADR 0014's note** also says that Phase 2 keeps author handles out of chunk text. This points at ADR 0019, so
    the per-post heading isn't read as Phase 2 attribution.
  - **Also updated:** the README's two "ADRs 0001–0018" mentions (requirements map and reference table) and CLAUDE.md's
    layout line now say 0001–0021. The changelog's existing second "Added" group under Unreleased was merged into one.
  - **Found, not changed:** `.env` has the `CRAWLER_USER_AGENT` line twice. A naive read joins both into a header
    with a newline, and the sites answered 400. The value is the same in both lines. `.env` is local and git-ignored,
    so this is left to the user.
  - **Verified:**
    - `git diff --stat main`: 11 files, +562 / −25 (587 lines), all under `docs/**`, `CLAUDE.md` and `README.md`.
    - The GraphRAG / Track grep matches only rejections (ADR 0019, CLAUDE.md, README, CHANGELOG).
    - ADR links resolve.
    - The README's only plan number is the "current as of P14" line.
    - No test or CI step reads docs.
- **2026-12-07: Closed out.** PR #19 merged. The plan index says ✅ done (PR #19), `CLAUDE.md` ticks P15a, and
  `docs/STATUS.md` lists the Phase 2 decisions as done. The CHANGELOG entries moved under `[P15a · M7]`. The earlier
  2026-12-04 docs entries that were still under Unreleased moved to their own heading, `[Phase 1] Docs follow-up`.
