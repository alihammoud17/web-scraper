# Phase 1 gaps

What happened to each limitation in the Phase 1 report (2026-12-03, "Limitations and next steps" in
[`report/report.pdf`](report/report.pdf)), then the problems found and fixed during Phase 2
([`CHANGELOG.md`](CHANGELOG.md)). No outside feedback list exists for Phase 1. The last column says why a gap is still
open. Current as of 2026-12-14 (P20).

| Gap | Status | Evidence | Why it stays open |
|---|---|---|---|
| **Phase 1 limitations** | | | |
| One slow site can hold up the others (one queue for all sites) | **Open** | ADR 0015; still one `crawl.tasks` queue | A queue per site, or skipping a site that isn't ready, changes the crawl core. Phase 2 needed one re-crawl (P15c), which passed every check, and its fixed plan list (ADR 0019) has no step for it |
| One RabbitMQ node | **Open** | ADR 0012 | Three nodes on one laptop would show nothing new. Quorum queues already replicate, so a cluster is a deployment change, not a code change |
| Fixed retry delays, with no randomness | **Open** | `RetryPolicy`; the rate limit and the random pauses within an attempt still prevent bursts | Randomness stops retries arriving together; the shared rate limit already does that |
| Browser workers not benchmarked | **Open** | `docs/benchmark/README.md` | The shared limit (0.2 navigations/s) caps the live site's speed whatever the worker count. The HTTP benchmark shows how workers scale |
| 3 Artifact Hub packages without a star count | **Open**, nothing to fix: their pages have no star control | `data/sample/README.md` | There is no count to collect |
| Counters on unchanged forum topics update only on a full crawl | **Open** | A 304 has no body (ADR 0009) | Fixing it means dropping conditional requests and their saving (550 of 600 pages answered 304) |
| The autoscaler holds the Docker socket | **Open**, by design for a local demo | ADR 0018 | Fine on my own machine; a shared server would need another way to scale |
| Licences limit what can be published | **Handled in Phase 2:** every document has a licence, or none, in one place, the view `document_licences`. `/ask`, the sample export and the dump all apply it | Migration `AddRepositoryLicences` (P18a); `docs/manual-testing.md` step 21 | — |
| **Found and fixed in Phase 2** | | | |
| No security gates in CI, and direct pushes to `main` were possible | **Fixed:** gitleaks, dependency review and audits, and CodeQL run before the CI. `main` takes pull requests only | ADR 0022; `docs/report/evidence/ci-gates.txt` (a fake key and a SQL injection each blocked the merge) | — |
| CI restore failing on NU1903 (a high-severity .NET advisory, 2026-12-10) | **Fixed:** the patched `Microsoft.Bcl.Cryptography` 10.0.16 is referenced directly | `docs/CHANGELOG.md`, P16a "Fixed" | — |
| Artifact Hub's new robots.txt rule (its view counter, found 2026-12-09) | **Fixed:** the worker's browser blocks that path, so a rendered page never requests it | `PlaywrightBrowserTests`; P15c | — |
| The Phase 1 data was crawled before the Phase 2 code | **Fixed:** the three sites were re-crawled live on the Phase 2 stack (2026-12-09, every check passing) | `docs/STATUS.md` (counts); P15c | — |
