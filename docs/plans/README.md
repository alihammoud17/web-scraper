# Plans

Every step of the project gets one detailed plan, approved before implementation. While it's implemented, the
plan's `## Changes` section records what was done differently and why (see the plan-changes rule in `CLAUDE.md`).

## Numbering
- **P = one plan**, numbered once, in order, across the whole project.
- **M = a milestone**, grouping plans by area of the brief.

This scheme was introduced on 2026-11-28 by the P6 alignment plan. Before that, milestones and plans were paired one to one
(`M3/P3`, `M4/P4`, `M5/P5`, then `M6` and later for everything else). The P3–P5 plan files keep their original
text, so they still use the old labels in places; the P5 plan's `## Changes` section maps its forward references
to the new numbers.

## Index
**Phase 1 closed on 2026-12-03:** every M1–M6 plan below is done and merged, and `main` is tagged `phase-1`.
**Phase 2** (plain RAG, ADR 0019) continues the numbering from P15 in milestones M7–M9. **Its plan list is fixed**
(the rows below, letters included). A plan too big for one PR of under about 1,000 changed lines is delivered as
"part 1 of 2" PRs of the same plan (as P16b's three PRs), never as a new number or letter.

| Milestone | Plan | Status | File |
|---|---|---|---|
| **M1 Foundations** | P1 Planning & decisions | ✅ done | none (see below) |
| | P2 Skeleton, Compose, CI | ✅ done | none (see below) |
| **M2 Distributed crawl core** | P3 Domain model & persistence | ✅ done (PR #1) | [2026-11-26-p3-domain-model-persistence.md](2026-11-26-p3-domain-model-persistence.md) |
| | P4 Crawl core & politeness | ✅ done (PR #2) | [2026-11-27-p4-crawl-core-politeness.md](2026-11-27-p4-crawl-core-politeness.md) |
| | P5 Queue, workers & fault tolerance | ✅ done (PR #3) | [2026-11-27-p5-queue-workers-fault-tolerance.md](2026-11-27-p5-queue-workers-fault-tolerance.md) |
| | P6 Alignment | ✅ done (PR #4) | [2026-11-28-p6-alignment.md](2026-11-28-p6-alignment.md) |
| **M3 Content pipeline** | P7 Processing & versioning (built against the GTA sites; generic parts kept) | ✅ done (PR #5) | [2026-11-29-p7-processing.md](2026-11-29-p7-processing.md) |
| | P8 Theme switch to Jenkins & CI/CD automation | ✅ done (PR #6) | [2026-11-29-p8-theme-switch.md](2026-11-29-p8-theme-switch.md) |
| | P9 JS rendering (Artifact Hub) & 500+ pages (forum pagination) | ✅ done (PR #7) | [2026-11-29-p9-js-rendering-pagination.md](2026-11-29-p9-js-rendering-pagination.md) |
| **M4 Serving** | P10 API, auth & search | ✅ done (PR #8) | [2026-12-01-p10-api-auth-search.md](2026-12-01-p10-api-auth-search.md) |
| | P11 Web UI in Next.js | ✅ done (PR #9) | [2026-12-01-p11-web-ui.md](2026-12-01-p11-web-ui.md) |
| **M5 Evaluation & delivery** | P12 Benchmark & data export | ✅ done (PR #11) | [2026-12-02-p12-benchmark-export.md](2026-12-02-p12-benchmark-export.md) |
| | P13 Report & video | ✅ done (PR #13; video after Phase 2) | [2026-12-03-p13-report-video.md](2026-12-03-p13-report-video.md) |
| **M6 Bonus** | P14 Autoscaling on queue length | ✅ done (PR #14, fix PR #15) | [2026-12-03-p14-autoscaling.md](2026-12-03-p14-autoscaling.md) |
| **M7 RAG core** | P15a Phase 2 decisions (ADRs 0019–0021, compliance re-check) | ✅ done (PR #19) | [2026-12-07-p15a-phase-2-decisions.md](2026-12-07-p15a-phase-2-decisions.md) |
| | P15b pgvector & model plumbing | ✅ done (PRs #20, #22) | [2026-12-07-p15b-pgvector-model-plumbing.md](2026-12-07-p15b-pgvector-model-plumbing.md) |
| | P15c Live re-crawl | ✅ done (PR #23) | [2026-12-09-p15c-live-recrawl.md](2026-12-09-p15c-live-recrawl.md) |
| | P16a Chunking | ✅ done (PRs #24, #25) | [2026-12-10-p16a-chunking.md](2026-12-10-p16a-chunking.md) |
| | P16b Embedding jobs | ✅ done (PRs #28, #29, #30, #31) | [2026-12-10-p16b-embedding-jobs.md](2026-12-10-p16b-embedding-jobs.md) |
| | P17 Hybrid search | ✅ done (PRs #33, #34, #35) | [2026-12-11-p17-hybrid-search.md](2026-12-11-p17-hybrid-search.md) |
| | P18a `POST /ask` | ✅ done (PRs #37, #38, #39) | [2026-12-11-p18a-ask.md](2026-12-11-p18a-ask.md) |
| | P18b Ask page | ✅ done (PR #54) | [2026-12-12-p18b-ask-page.md](2026-12-12-p18b-ask-page.md) |
| **M8 Evaluation** | P19 Evaluation (incl. prompt-injection checks) | ✅ done (PRs #56, #57, #58) | [2026-12-12-p19-evaluation.md](2026-12-12-p19-evaluation.md) |
| **M9 Phase 2 delivery** | P20 Report, data dump & video | ✅ done (PRs #60–#67) | [2026-12-13-p20-report-dump-video.md](2026-12-13-p20-report-dump-video.md) |
| | P21 Re-ranking (bonus) | ⏳ planned | none yet |

**Unnumbered docs plan:** [2026-12-11-phase-2-plan-sync.md](2026-12-11-phase-2-plan-sync.md) (M7, ✅ done)
syncs the docs with this fixed list and records where ADRs 0019–0021 differ from the merged code.

**Renumbering (2026-11-29):** the theme switch became its own plan, P8, so the later plans moved up by one (JS rendering
P8 → P9, API P9 → P10, Web UI P10 → P11, Benchmark P11 → P12, Report P12 → P13, Autoscaling P13 → P14). Earlier plans keep
their text; references to the old numbers in them mean the plans as they were then.

### P1 and P2: no plan files
P1 and P2 were carried out before plans were saved as files. Their record is:
- **P1 Planning & decisions:** ADRs 0001–0009 in [`docs/decisions/`](../decisions/) (language, queue, database,
  shared state, headless browser, UI, solution layout, auth, change detection) and the CHANGELOG section
  `[P1 · M1] Planning: 2026-11-23`.
- **P2 Skeleton, Compose, CI:** commits `fbae37e` (solution scaffold) to `f51aaad` (README, CLAUDE.md, ADRs and
  compliance notes), all on 2026-11-23, and the CHANGELOG section `[P2 · M1] Skeleton: 2026-11-23`.

## Rules for new plans
- File name: `YYYY-MM-DD-pN-<slug>.md` (e.g. `2026-11-29-p7-processing-versioning.md`). Letters
  (`2026-12-07-p15a-phase-2-decisions.md`) exist only for the plans in the fixed list above; a big plan is split into
  PRs of the same plan, never a new letter. Existing file names stay as they are.
- The header has a milestone line right after the date:
  ```markdown
  - **Date:** YYYY-MM-DD
  - **Milestone:** Mx <milestone name>
  ```
- Add the plan to the index above and keep its status current (⏳ planned → 🔄 in progress → ✅ done).
