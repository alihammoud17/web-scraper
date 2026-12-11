# Sync the repo with the Phase 2 plan list (docs only, no plan number)

- **Date:** 2026-12-11
- **Milestone:** M7 RAG core
- **Branch:** `docs/phase-2-plan-sync` (one PR, about 80 changed lines)
- **Goal:** make every doc agree with the fixed Phase 2 plan list (P15a–P21), record where the ADRs 0019–0021 differ
  from the code that was merged, and fix stale status lines. Code that is missing goes to the plan that owns it.
- **Status:** done
- **Approval:** confirmed via /save-plan (approved in the conversation)

## Findings

### 1. Plan names and work in the wrong plan
- **No unknown plan IDs.** Every reference in the repo (code, docs, scripts) is one of P15a, P15b, P15c, P16a, P16b,
  P17, P18a, P18b, P19, P20 or P21. There is no "P16c", "P17a", M10 or similar.
- **The rule for splitting plans contradicts the fixed list:**
  - `docs/plans/README.md:17-18` says "A plan split into PRs of under about 1,000 changed lines takes a letter."
  - `docs/plans/README.md:61` and `CLAUDE.md:161` say "a plan split into parts adds a letter."
  - Both invite new plan IDs. In practice a big plan already became numbered PRs of the same plan (P16b's PR 1, 2
    and 3), which is the rule to keep.
- **The model jobs are listed under the wrong plan.** ADR 0019's table puts "model jobs" in P15b. They were actually
  built in P16b (index jobs), and request-reply belongs to P17. The P15b and P16b plans and CLAUDE.md already say so;
  only the ADR is stale.
- **The P16a backfill moved to P16b.** That move is recorded in both plans' Changes sections, so nothing to fix.

### 2. Drift between the code and ADRs 0019–0021 or the CLAUDE.md rules
- **These match the rules:**
  - Only the Worker references `Scraper.Infrastructure.Ai`.
  - Application references `Microsoft.Extensions.AI.Abstractions` only.
  - The models and settings match ADR 0020.
  - The ledger writes one row per call, plus cache-hit rows.
  - The cache key is (model, hash).
  - Emails and mentions are masked, and author handles stay in metadata.
  - All three sites pass the gate, so chunking needs no site filter.
- **ADR 0021 wording (docs only, fixed in this PR):**
  - It says "a `vector(768)` column", but the code uses a separate `embeddings` table keyed by
    (model, content_hash) and kept outside the EF model.
  - It says writes happen "in the same transactions as the rest", but they are actually per-batch transactions
    after the version commits, which is what ADR 0020 requires.
- **ADR 0020 wording (docs only, fixed in this PR):**
  - It describes the ledger with "purpose (`embed`, `ask`) … status", but the code has `kind` (`Embed` | `Chat`),
    `succeeded` and `cache_hit`.
  - It says "every call passes the same rate limit", but no model rate limit exists.
- **Code that isn't built yet goes to the plan it belongs to (not this PR):**
  - **P17:** request-reply over RabbitMQ (only `ModelJobOptions` exists today), embedding the query with the
    `search_query: ` prefix, the degraded keyword-only fallback, and the decision on how concepts are used (ADR 0019).
  - **P18a:** the rate limit on model calls / `/ask`, and the daily cost cap.
  - **Not in any plan:** autoscaling on `index.tasks`. P16b listed it as out of scope, and it stays that way.

### 3. Housekeeping
- **These are fine:**
  - The P16b plan is marked `done`.
  - The plan index shows PRs #28–#31.
  - The CHANGELOG has `[P16b · M7] … 2026-12-11` with an empty `[Unreleased]` above it.
  - The STATUS date is 2026-12-11.
  - The README architecture and `manual-testing.md` both say "current as of P16b".
  - The manual-testing steps 18 (P16a) and 19 (P16b) exist.
- **These lines are stale:**
  - `docs/STATUS.md:30` (P15b row) says "Nothing calls a model yet".
  - `docs/STATUS.md:33` (P15c row) says "the content P16a will chunk".
  - `docs/manual-testing.md:1050` (step 17) says "Nothing calls a model yet: the embedding and answer jobs come with
    the next plans".

### 4. What P17 needs from P16b
- **Chunk `tsvector`:** done. `chunks.search_vector` is generated from `embed_text`, has a GIN index, and is part of
  `current_chunks`.
- **Embeddings for every current version:** done on the local stack (the P16b evidence shows every one of the 25,038
  current chunks has a vector, and a second `--reindex` queued 0 jobs). But that is local data: a fresh database needs
  `worker --reindex` (about 80 minutes on the CPU).
- **The backfill run:** done once, on the 2026-12-09 crawl. P17 should start by checking it with one SQL count
  (current chunks with no vector = 0) and record the result.
- **Not yet done:** the request-reply plumbing for queries. It is P17's own work (see item 2).

## Steps
- [x] 1. **`CLAUDE.md`:**
  - Phase 2 rule 10: "The plan list is fixed (docs/plans/README.md); split big plans into parts, never new numbers."
  - Line 161: the existing letters (P15a–c, P16a–b, P18a–b) are part of the fixed list, and a split adds PRs
    ("part 1 of 2"), never a letter.
- [x] 2. **`docs/plans/README.md`:**
  - Lines 17-18 and 61: the same rule (fixed list, big plan = PRs of the same plan).
  - Add a link to this sync plan under the index. It gets no row, because it has no number.
- [x] 3. **ADR 0019:** a dated "Updated 2026-12-11" note under the plan table: the model jobs were built in P16b
  (index jobs) and P17 (request-reply), not P15b, and the list is fixed.
- [x] 4. **ADR 0020:** an "Updated" note:
  - The ledger columns as built (`kind`, `succeeded`, `cache_hit`).
  - The model rate limit doesn't exist yet: it is built with `/ask` in P18a.
  - Request-reply is built in P17.
- [x] 5. **ADR 0021:** an "Updated (P16b)" note: a separate `embeddings` cache table keyed by (model, content_hash),
  with HNSW cosine, hand-written SQL, per-batch transactions after the commit, joined to chunks by hash.
- [x] 6. **`docs/STATUS.md`:** fix the two stale rows (finding 3).
- [x] 7. **`docs/manual-testing.md`:** fix step 17's stale sentence and point it to step 19.
- [x] 8. **`docs/CHANGELOG.md`:** add one entry under `[Unreleased]` → Changed: the plan list is fixed, the ADR notes,
  and the stale status and testing lines.

## Tests
No code changes, so no automated tests. Verification (manual, docs):
- `grep` for plan IDs that aren't on the list → none.
- Check that the edited Markdown renders (no Mermaid changes).
- The diff stays under 100 lines.

## Decisions & trade-offs
- **ADRs get dated "Updated" notes rather than rewritten text,** as ADR 0012 already does: the original decisions stay
  readable and the notes say what was built.
- **This sync has no plan number:** the Phase 2 plan list is fixed, so docs-only housekeeping doesn't take one.
- **Code that is missing is only recorded here,** for P17 and P18a, not built in this PR.
- **No README or diagram change:** no component, queue, table or flow changes.

## Alternatives considered
None discussed.

## Out of scope
- Any code change.
- **For later plans (recorded here, not done in this PR):**
  - **P17:** request-reply on RabbitMQ; query embedding with `search_query: `; the keyword-only fallback when the reply
    times out; the concepts decision; first step: the SQL check that every current chunk has a vector.
  - **P18a:** the rate limit on `/ask` (model calls), and the daily cost cap from `model_calls`.
- Autoscaling on `index.tasks`.

## Changes
- **2026-12-11: Implemented as planned, on `docs/phase-2-plan-sync`.**
  - Steps 1–8 as approved. The ADR notes go at the end of each ADR's Consequences, in the dated *Updated* style
    of ADR 0012; ADR 0019's note goes under its plan table.
  - **Size:** about 45 changed lines outside this file, and about 165 with it (the plan file itself is about 120),
    which is over the "about 100" in Verification. That estimate counted only the edits; still far under the ~1,000 limit.
  - **Verified:** the plan-ID search finds only P15a–P21 (plus "P16c" and "P17a" in this plan's own sentence saying
    neither exists; the bare "P15" means the numbering start). The stale phrases are gone from the current docs; they
    remain only in history (an old CHANGELOG entry, the P15b plan) and in this plan's findings. No Mermaid was
    touched; the edited tables keep their column counts.
