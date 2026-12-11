# ADR 0022: CI security gates and branch rules

**Status:** Accepted (2026-12-12). Not part of a plan: CI configuration outside the fixed plan list.

## Context
Until now, CI (ADR 0001's GitHub Actions) built and tested every pull request, but nothing checked the code or its
dependencies for vulnerabilities, and nothing stopped a direct push to `main`. The repository is public. GitHub's secret
scanning and push protection were already on; they know provider token formats only. `phase-1-branch` is the frozen
Phase 1 snapshot (no commits of its own, behind `main`; also tagged `phase-1`).

## Decision
**Security checks run first on every pull request and push to `main`, and the CI runs only if they pass.** All of it
lives in `.github/workflows/ci.yml`: only jobs of one workflow can wait for each other.

| Job | What it checks | Fails on |
|---|---|---|
| `secrets` | gitleaks over the commits of the PR or push; default rules, minus `data/sample/` (`.gitleaks.toml`) | any finding |
| `dependencies` | dependency review (what a PR adds or changes), `dotnet list package --vulnerable --include-transitive`, `pnpm audit --prod` | high or critical |
| `Analyze (csharp)`, `Analyze (javascript-typescript)`, `Analyze (actions)` | CodeQL, default query suite. C# is built for real (`build-mode: manual`, the SDK from `global.json`); TypeScript and the workflows need no build | a security alert of medium or higher, or an error-level alert |

- `build-test`, `web` and `docker` need all three gates; `e2e` needs `web`. A failed gate skips the CI.
- **CodeQL fails its own job.** The analysis passes even when it finds something, so a last step reads the results
  file and fails on the same threshold as the code-scanning rule below.
- **Least privilege:** the workflow reads the repository only; CodeQL may also upload results, the secret scan may
  read pull requests. Every action is pinned to a commit SHA, every job has a timeout.
- **Dependabot** (`.github/dependabot.yml`) proposes weekly updates for NuGet, npm and the actions' SHAs. It never
  updates `Microsoft.Playwright` (its version must equal the worker's image tag) and never moves framework-tied
  packages off .NET 10. Its PRs can't carry a changelog line (a push to a Dependabot branch stops its rebases), so the
lines for merged updates come in a follow-up PR.

**Branch rules** (repository rulesets, nobody can bypass them, the owner included):
- `main`: a pull request is required (no approvals: a sole author can't approve their own PR); the branch must be up
  to date; every conversation resolved; linear history; the checks above plus `build-test`, `web`, `e2e` and `docker`
  required; the code-scanning rule for CodeQL (security alerts medium or higher, alerts at error); no force push, no
  deletion.
- `phase-1-branch`: locked (read-only), no deletion.

**Repository settings:** the workflow token is read-only by default and can't approve pull requests; workflows from
outside contributors' pull requests wait for approval; Dependabot alerts on. Secret scanning's non-provider patterns and
validity checks stay off: GitHub doesn't offer them for a personal account's repository (tried 2026-12-12); gitleaks
covers generic secrets instead.

## Rejected alternatives
| Decision | Rejected alternative |
|---|---|
| Gates as jobs in `ci.yml` | **A separate security workflow**: the CI couldn't wait for it. `workflow_run` chains workflows but doesn't report its result on the pull request, so it can't be a merge check. |
| CodeQL C# `manual` build | **`build-mode: none`** (MultiTenantSaaSApi's choice): no build, but it resolves packages with whatever SDK the runner has. As a merge gate, the scan should see the same build as CI. |
| Default query suite | **`security-extended`**: more findings and more noise, which matters when every finding stops the CI. It can be switched on later. |
| gitleaks, with `data/sample/` excluded | **GitHub push protection only**: provider formats only. **Scanning `data/sample/` too**: 442 false hits in crawled public pages (plugin versions, documentation examples), none real. |
| `phase-1-branch` locked | **The same rules as `main`**: pull requests and scans on a branch that should never change. |
| No approvals, no CODEOWNERS | They would lock out the only author. |
| No weekly CodeQL schedule | In `ci.yml` it would run the whole CI weekly; CodeQL already runs on every PR and push to `main`. |

## Consequences
- **Tested 2026-12-11** ([`docs/report/evidence/ci-gates.txt`](../report/evidence/ci-gates.txt)): a direct push to
  `main` and one to `phase-1-branch` were rejected; a PR with a fake key failed `secrets`, and one with a SQL injection
  failed `Analyze (csharp)` (`cs/sql-injection`, 8.8). In both PRs the four CI jobs never started and the merge was
  blocked.
- **Nobody pushes to `main` directly.** Every change, docs included, goes through a pull request and the whole CI.
- **Slower pull requests:** the CI starts after the slowest gate, CodeQL's C# build.
- **The code must stay clean:** the CodeQL step counts every finding in the code, not only new ones. A false positive
  is excluded in the code or with a CodeQL query filter, recorded here; a dismissal in GitHub's UI doesn't reach the
  results file.
- **Excluded from CodeQL:** `tests/**/Fixtures/**`. The first run (PR #41) found 10 alerts, all
  `js/functionality-from-untrusted-source` (severity 6.0) in saved jenkins.io pages there: the pages load CDN scripts
  without an integrity hash. They are third-party HTML our extractors parse in tests; the application never serves
  them. Nothing was found in our own code.
- **A secret inside `data/sample/`** is not caught by gitleaks; push protection still catches known token formats.
