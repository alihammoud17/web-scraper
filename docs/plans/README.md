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
| Milestone | Plan | Status | File |
|---|---|---|---|
| **M1 Foundations** | P1 Planning & decisions | ✅ done | none (see below) |
| | P2 Skeleton, Compose, CI | ✅ done | none (see below) |
| **M2 Distributed crawl core** | P3 Domain model & persistence | ✅ done (PR #1) | [2026-11-26-p3-domain-model-persistence.md](2026-11-26-p3-domain-model-persistence.md) |
| | P4 Crawl core & politeness | ✅ done (PR #2) | [2026-11-27-p4-crawl-core-politeness.md](2026-11-27-p4-crawl-core-politeness.md) |
| | P5 Queue, workers & fault tolerance | ✅ done (PR #3) | [2026-11-27-p5-queue-workers-fault-tolerance.md](2026-11-27-p5-queue-workers-fault-tolerance.md) |
| | P6 Alignment | ✅ done (PR #4) | [2026-11-28-p6-alignment.md](2026-11-28-p6-alignment.md) |
| **M3 Content pipeline** | P7 Processing & versioning | ✅ done (PR #5) | [2026-11-29-p7-processing.md](2026-11-29-p7-processing.md) |
| | P8 JS rendering & 500+ pages (starts by replacing Site B; candidate: Plebmasters Forge, compliance check first, see `docs/compliance/sites.md`) | ⏳ planned | |
| **M4 Serving** | P9 API, auth & search | ⏳ planned | |
| | P10 Web UI | ⏳ planned | |
| **M5 Evaluation & delivery** | P11 Benchmark & data export | ⏳ planned | |
| | P12 Report & video | ⏳ planned | |
| **M6 Bonus** | P13 Autoscaling on queue length | ⏳ planned | |

### P1 and P2: no plan files
P1 and P2 were carried out before plans were saved as files. Their record is:
- **P1 Planning & decisions:** ADRs 0001–0009 in [`docs/decisions/`](../decisions/) (language, queue, database,
  shared state, headless browser, UI, solution layout, auth, change detection) and the CHANGELOG section
  `[P1 · M1] Planning: 2026-11-23`.
- **P2 Skeleton, Compose, CI:** commits `fbae37e` (solution scaffold) to `f51aaad` (README, CLAUDE.md, ADRs and
  compliance notes), all on 2026-11-23, and the CHANGELOG section `[P2 · M1] Skeleton: 2026-11-23`.

## Rules for new plans
- File name: `YYYY-MM-DD-pN-<slug>.md` (e.g. `2026-11-29-p7-processing-versioning.md`). Existing file names stay as they are.
- The header has a milestone line right after the date:
  ```markdown
  - **Date:** YYYY-MM-DD
  - **Milestone:** Mx <milestone name>
  ```
- Add the plan to the index above and keep its status current (⏳ planned → 🔄 in progress → ✅ done).
