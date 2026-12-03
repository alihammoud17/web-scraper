# P14: Bonus: autoscale workers on queue length

- **Date:** 2026-12-03
- **Milestone:** M6 Bonus
- **Branch:** `p14-autoscaling` (from `main` at `ee76c9c`)
- **Goal:** The worker count follows the work queue length automatically, within limits (min, max, messages per
  worker, cooldown, hysteresis), and everything still starts with `docker compose up`.
- **Status:** done
- **Approval:** confirmed via /save-plan (2026-12-03)

## Drift check (read 2026-12-03)
Read: `CLAUDE.md`, `docs/plans/README.md`, the P3–P13 plans (the parts that touch P14), ADRs 0011, 0012 and 0015,
`docker-compose.yml`, `.env.example`, CI, `scripts/lib.sh` and the demos, the messaging, worker and health code, and
the dashboard.

| # | Drift | Effect on P14 |
|---|---|---|
| 1 | **`docker compose up` starts 1 worker, not 2.** The worker service has no `scale`/`replicas`. But the video script ("two workers"), `restore_workers 2`, the benchmark's restore and README §8 ("2 workers with default settings") all assume 2 | The autoscaler's **minimum of 2** makes the documented default true. The README and report wording follow it |
| 2 | **P13 is merged (PR #13), but its entries are still under CHANGELOG `Unreleased`** | Step 1 closes out P13 |
| 3 | **P13 risk 9:** if P14 lands after the report, it must update report §6, "Limitations", Appendix A and the M6 line, rebuild the PDF, and use the video's 30 s reserve | Step 7 |
| 4 | **The drain window is shorter than the attempt timeout.** The consumer gets `ShutdownTimeout − 5 s` = 20 s to drain, but `Crawler__AttemptTimeoutSeconds` is 30. A slow task (mostly a browser render) can outlast the window on scale-in | No loss: the task is left unacked and redelivered, and the stores are idempotent. This is risk 4, and it is not changed here |
| 5 | `RabbitMqQueueStats` counts **ready** messages only (passive declare). Unacked in-flight messages and retry-tier messages aren't counted | Decision 3: the autoscaler scales on the backlog, which is the same number the dashboard shows |
| 6 | The demo and benchmark scripts pin worker counts (`workers N` in `lib.sh`) | A running autoscaler would fight them. Step 5 has `lib.sh` stop the autoscaler while a script pins a count, and start it again on exit |
| 7 | The README architecture diagram says "current as of P11" | It becomes P14 |
| 8 | The untracked `Claude outputs/` folder at the repo root | Not touched |

## Steps (one commit each, and every commit updates `docs/CHANGELOG.md`)

- [x] **1. `docs: close out P13 and add the P14 plan`**
  - CHANGELOG: `Unreleased` becomes `[P13 · M5] Report & video script: 2026-12-03 (PR #13)`, and a new empty
    `Unreleased` is added.
  - Plan index: P14 🔄, linked to this file.

- [x] **2. `feat(application): add the autoscaling policy`**
  - `Scraper.Application/Scaling/AutoscalePolicy.cs` is a pure function:
    `Decide(options, state, readyMessages, currentWorkers, now)` returns a `ScalingDecision` (target, reason).
  - Wanted count: `needed = clamp(ceil(ready / MessagesPerWorker), Min, Max)`.
  - **Scale out** to `needed` on a single reading.
  - **Scale in** only after the lower target has held for `ScaleInDelaySeconds`. It then goes to the *highest*
    `needed` seen in that window. This is the hysteresis.
  - **Cooldown:** no change within `CooldownSeconds` of the last one.
  - Below `Min` (for example, after a worker crash) it always scales up to `Min` straight away.
  - Also adds `AutoscalerOptions`, validated at startup: Min ≥ 1, Max ≥ Min, MessagesPerWorker ≥ 1.

- [x] **3. `feat(autoscaler): add the autoscaler service and its container`**
  - New project `src/Scraper.Autoscaler` (Worker Service), added to the `.slnx`.
  - `AutoscalerService` polls every 5 s: queue length from `RabbitMqQueueStats`, current workers from
    `docker compose ps -q worker`. It applies the policy and calls `ComposeScaler`.
  - `ComposeScaler` runs
    `docker compose --project-directory /project -p <project> up -d --no-build --no-deps --no-recreate --scale worker=N worker`.
    It reads the project name from the autoscaler's own container label `com.docker.compose.project`, so any project
    name works.
  - Every decision is logged on one line: `Scaling worker 2 → 4: queue 137 ready, 20 per worker`. "Holding" readings
    log at Debug only.
  - `Scraper.Infrastructure/Scaling/RedisAutoscalerLog.cs` writes `autoscaler:status` (JSON, TTL 30 s, refreshed each
    poll) and `autoscaler:decisions` (LPUSH and LTRIM to 20 entries). The same class reads them back for the API.
  - The project registers only RabbitMQ, the topology, the queue stats and Redis. It doesn't call `AddInfrastructure`,
    so it needs no Postgres settings.
  - `Dockerfile`: an SDK build stage, `dotnet/runtime:10.0`, and the `docker` CLI plus the compose plugin copied from a
    pinned `docker:<ver>-cli` image. The exact tag is checked at implementation time.
  - Compose service `autoscaler`:
    - mounts the socket and `.:/project:ro`;
    - gets the RabbitMQ and Redis settings and the 5 new settings;
    - publishes no ports and doesn't restart on its own (`restart: "no"`);
    - `depends_on`: rabbitmq and redis healthy, worker started.
  - The architecture test gains one rule: the Autoscaler references neither `Scraper.Infrastructure.Browser` nor
    EF Core.

- [x] **4. `feat(api,web): show autoscaling on the dashboard`**
  - API: `GET /autoscaler` (viewer) returns `AutoscalerStatusResponse`:
    - `state` is running, or stopped when the status key has expired;
    - min, max, messagesPerWorker, currentWorkers, targetWorkers, updatedAt;
    - the last 10 decisions: time, from, to, queue length, reason.
  - It reads through an `IAutoscalerStatusReader` port, so the API tests can fake it.
  - Contract and types: OpenAPI snapshot rewritten, `pnpm gen:api`.
  - Web: `loadDashboard` also fetches `/autoscaler`. A new "Autoscaling" panel shows `Workers 2 → 4 (min 2, max 4)`
    and a short decision list. When the autoscaler is stopped, the panel says "Autoscaler stopped; worker count is
    fixed".

- [x] **5. `feat(scripts): add the autoscaling demo and keep the other demos on fixed workers`**
  - `lib.sh`: `workers()` runs `docker compose stop autoscaler` first, and `restore_workers` starts it again. The
    benchmark gets this through `lib.sh`.
  - New `scripts/demo-autoscale.sh`, which prints PASS/FAIL:
    1. **Scale out, drain, scale in.** Short demo settings: cooldown 10 s, scale-in delay 20 s, 20 messages per
       worker. Crawl `http://testsite-bench:8080/delay/300/tree/<key>` (585 pages, 0.3 s each).
       - Check: workers rise to 4 and the queue drains to 0.
       - Check: the job is `Completed`, 585/585 tasks `Succeeded`, 585 fetch rows, 0 duplicate URLs.
       - Check: workers fall back to 2, and the decisions appear in both the log and `GET /autoscaler`.
    2. **Scale in under load (the safe scale-in proof).** While a second crawl runs on 4 workers, recreate the
       autoscaler with `AUTOSCALER_MAX_WORKERS=2`. It scales 4 → 2 with tasks in flight.
       - Check: the stopped containers' logs show `Finished in-flight task, acked` (or that they had no task in
         flight).
       - Check: the job is `Completed` and every task `Succeeded`.
       - Check: fetch rows equal tasks, and `max(attempt_count) = 1`, so nothing was redelivered, lost or duplicated.
  - The output is saved to `docs/report/evidence/demo-autoscale.txt`.

- [x] **6. `docs: ADR 0018 autoscaling, README, CLAUDE.md`**
  - ADR 0018 records decisions 1–6 below, including the socket's security cost.
  - README:
    - intro sentence and Manual testing milestone updated;
    - architecture diagram gets the autoscaler with arrows to the socket, RabbitMQ and Redis, and "current as of P14";
    - Services gets the autoscaler;
    - Everyday commands notes that `--scale` holds only while the autoscaler is stopped;
    - new Manual testing step 14 (by hand plus `demo-autoscale.sh`, with expected output).
    - Every diagram is checked to still render.
  - CLAUDE.md: layout (`src/Scraper.Autoscaler`, `Scaling/`), the settings list, the P14 box ticked, and the new demo
    in `scripts/`.

- [x] **7. `docs(report): autoscaling in the report and video script, rebuild the PDF`**
  - Report: §6 gets a new subsection "Autoscaling". "Limitations" loses its autoscaling bullet. Appendix A's bonus row
    becomes "Done", pointing to the evidence file. The M6 line is updated.
  - Report diagrams: the architecture `.mmd` is copied from the README.
  - `scripts/build-report.sh` must print PASS.
  - Video script: the 30 s reserve becomes the autoscale segment (burst → 4 → drain → 2, as seen on the dashboard).

- [x] **8. `docs: close P14`**
  - Plan status set to done, the plan's `## Changes` filled in, the index updated.

## Tests
- **Unit (`tests/Scraper.Application.Tests`, `dotnet test`): `AutoscalePolicyTests`.**
  - scales out on one reading; clamps to max;
  - doesn't scale in before the delay; scales in to the window's highest target after it;
  - the cooldown blocks changes;
  - scales up at once when below min;
  - an empty queue goes to min;
  - option validation.
- **Unit (autoscaler, `tests/Scraper.Autoscaler.Tests`, `dotnet test`):**
  - `ComposeScaler` builds the exact argument list, with a fake process runner;
  - the service logs and records a decision when it scales, and only then.
- **Integration (`[RedisFact]`, needs `SCRAPER_TEST_REDIS`):** `RedisAutoscalerLog` round-trip; the list is trimmed to
  20; status expires.
- **Architecture (`ArchitectureTests.cs`):** the new Autoscaler rule.
- **API (`tests/Scraper.Api.Tests`, `dotnet test`):**
  - `/autoscaler` added to the auth × role matrix and the coverage guard;
  - running and stopped responses;
  - OpenAPI snapshot (`SCRAPER_UPDATE_OPENAPI=1 dotnet test --filter OpenApiSnapshot` to rewrite).
- **Web component and unit (Vitest, `pnpm test`):**
  - the panel component in its running, stopped and no-decisions states;
  - `dashboard.test.ts` covers the new fetch.
- **E2E (`pnpm e2e`, stack running):** the dashboard shows the Autoscaling panel with state "running" in the compose
  stack in CI.
- **End to end (scripts, stack running):** `scripts/demo-autoscale.sh` prints PASS. `scripts/demo-worker-kill.sh` still
  prints PASS with the autoscaler stopped and restarted around it.

## New settings
In `.env.example`, and in compose as `${VAR:-default}`. None are secret.
```
# Autoscaler (P14): keeps the worker count between min and max based on the work queue length.
# Stop it (docker compose stop autoscaler) to pin a count with --scale.
AUTOSCALER_MIN_WORKERS=2
AUTOSCALER_MAX_WORKERS=4
# Ready messages one worker is expected to handle; target = ceil(queue / this), clamped to min..max:
AUTOSCALER_MESSAGES_PER_WORKER=20
# Minimum seconds between two scaling changes:
AUTOSCALER_COOLDOWN_SECONDS=30
# Scale in only after the lower target has held this long (hysteresis):
AUTOSCALER_SCALE_IN_DELAY_SECONDS=60
```
On the .NET side these are `Autoscaler__MinWorkers`, `__MaxWorkers`, `__MessagesPerWorker`, `__CooldownSeconds` and
`__ScaleInDelaySeconds`, listed in CLAUDE.md's settings.

## Files touched
- **New:**
  - `src/Scraper.Autoscaler/` (csproj, `Program.cs`, `AutoscalerService.cs`, `ComposeScaler.cs`, `Dockerfile`,
    appsettings)
  - `src/Scraper.Application/Scaling/` (`AutoscalePolicy.cs`, `AutoscalerOptions.cs`, `ScalingDecision.cs`,
    `IAutoscalerStatusReader.cs`)
  - `src/Scraper.Infrastructure/Scaling/RedisAutoscalerLog.cs`
  - `src/Scraper.Api/AutoscalerEndpoints.cs`
  - `src/Scraper.Contracts/AutoscalerStatusResponse.cs`
  - `src/Scraper.Web/src/components/dashboard/autoscaler-panel.tsx` (+ test)
  - `tests/Scraper.Autoscaler.Tests/`
  - `scripts/demo-autoscale.sh`
  - `docs/decisions/0018-autoscaling.md`
  - `docs/report/evidence/demo-autoscale.txt`
  - this plan
- **Changed:**
  - `DistributedScraper.slnx`, `docker-compose.yml`, `.env.example`, `Directory.Packages.props` (only if a package is
    needed)
  - `src/Scraper.Api/Program.cs`, `openapi.json`
  - `src/Scraper.Web/src/lib/server/dashboard.ts` (+ test), `dashboard-live.tsx`, `schema.d.ts`, `types.ts`, an e2e
    spec
  - `tests/Scraper.Api.Tests/EndpointMatrix.cs` and the related tests, `ArchitectureTests.cs`, a Redis integration test
  - `scripts/lib.sh`
  - `README.md`, `CLAUDE.md`, `docs/CHANGELOG.md`, `docs/plans/README.md`
  - `docs/report/report.md`, `report.pdf`, `diagrams/architecture.mmd`, `img/*.png`, `video-script.md`
- CI needs no change: `docker compose build` and `dotnet test` pick up the new project automatically.

## Done criteria
- `docker compose up --build -d` alone starts the autoscaler, and within about 10 s it brings the workers to 2.
- `scripts/demo-autoscale.sh` prints PASS:
  - scales out to 4, drains, scales back to 2;
  - scale-in under load loses and duplicates nothing (`max(attempt_count) = 1`, fetch rows = tasks).
- Every scaling decision appears as one log line and on the dashboard panel within 5 s.
- After autoscaling, a host `docker compose up -d` doesn't *recreate* the existing workers. It may reset the count,
  which the autoscaler then corrects.
- The other demos and the benchmark still print PASS. They stop the autoscaler and restore it.
- `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`, `pnpm lint typecheck test build check:bundle` and
  `pnpm e2e` all pass, and CI is green.
- The CHANGELOG, README (diagrams render, step 14, "current as of P14"), CLAUDE.md, ADR 0018, the report PDF
  (`build-report.sh` PASS), the video script, this plan's `## Changes` and the index are all updated.

## Decisions & trade-offs
1. **How to scale: run `docker compose` inside the container, over the mounted socket.** It runs exactly the command
   the README gives a person (`up -d --scale worker=N`). Compose keeps container numbering, labels, network aliases and
   env from the one compose file. On scale-in it stops the highest-numbered workers with `stop_grace_period: 30s`,
   which means SIGTERM and so P5's graceful drain.
2. **Security cost of the socket, accepted with limits.** Access to `/var/run/docker.sock` is root on the host:
   anything holding it can start a privileged container that mounts `/`. Either way of scaling needs the socket, so the
   cost is the same for both. Limits:
   - only the autoscaler gets the socket;
   - it publishes no port and takes no input from the network;
   - the dashboard and API only *read* its status from Redis;
   - its one command is fixed, and only N varies, clamped to Min..Max;
   - it never fetches target sites;
   - the repo is mounted read-only.

   The report states plainly that this is fine for a local demo and not for a shared host.
3. **Queue depth comes from `RabbitMqQueueStats` (AMQP passive declare).** The code already exists and is tested, the
   number matches what the dashboard shows, and no second protocol or credential path is needed. In-flight tasks don't
   need scaling capacity: scale-in waits for them.
4. **Hysteresis is a scale-in delay. Scale out at once, scale in only after the lower target has held for 60 s, to the
   highest target in that window, plus a 30 s cooldown after any change.** A crawl's queue oscillates as pages publish
   children, and this follows the same idea as Kubernetes' HPA scale-down window.
5. **Decisions are shown through Redis (status key plus a 20-entry list) and `GET /autoscaler`.** The dashboard needs
   only recent decisions, and the log keeps the full history.
6. **Defaults: min 2, max 4, 20 messages per worker.**
   - Min 2 fixes drift 1 and keeps a spare worker if one crashes.
   - Max 4 is the largest count the P12 benchmark measured. Each worker can also start a Chromium.
   - The report says why a higher max wouldn't help the live sites: their limits of 1, 0.5 and 0.2 req/s are already
     saturated by 1–2 workers (P12). Scaling pays off on `testsite-bench`.

## Alternatives considered
| Chosen | Rejected | Why rejected |
|---|---|---|
| `docker compose` CLI in the container (1) | **Docker Engine API (Docker.DotNet)** | The API has no "scale" outside Swarm. Scale-out would mean cloning a worker's config by hand (image, env, labels, `container-number`, network aliases), which reimplements Compose and can drift from the compose file |
| The raw socket, with limits (2) | **A socket proxy (docker-socket-proxy)** | Compose needs the container, network and image endpoints, so the proxy would block almost nothing and add a container |
| `RabbitMqQueueStats` over AMQP (3) | **The management HTTP API** | It also gives unacked counts, but it makes the management plugin a runtime dependency and adds an HTTP client |
| A scale-in delay (4) | **A value band (separate up and down thresholds per worker)** | A second number to tune, and it still flaps when the queue hovers at the lower edge |
| Redis status and decisions list (5) | **A Postgres table plus a migration** | Durable history nobody asked for, and Postgres would become a dependency of the autoscaler |
| Min 2 (6) | **Min 1** | `docker compose up` would keep one worker, which contradicts the docs and leaves no spare |

## Out of scope
- Scaling anything other than `worker`.
- Docker Swarm or Kubernetes.
- Per-site queues (the head-of-line blocking from ADR 0015).
- Scaling on unacked or retry-tier messages.
- Changing the shutdown timeouts.

## Risks
1. **The socket gives root on the host** (decision 2). It is documented in ADR 0018, the README and the report, and
   limited to one container with a fixed command and no inbound input.
2. **Running Compose from inside the container could see a different config** (paths under `/project`) and recreate
   workers. `--no-recreate --no-deps --no-build` prevent that, and done criterion 4 checks it.
3. **A host `docker compose up -d` or a manual `--scale` fights the autoscaler.** The count resets to the file's default
   until the next decision. This is documented. The scripts stop the autoscaler while they pin counts.
4. **A task longer than the 20 s drain window is cut off at scale-in.** It is left unacked and redelivered, so it isn't
   lost (drift 4). The demo uses 0.3 s pages, so its `max(attempt_count) = 1` check is deterministic.
5. **The socket path or permissions differ by host** (Docker Desktop on macOS or Linux). The container runs as root so
   it can use the socket (stated in the ADR). The demo is tested on this Mac, and CI checks the compose build and the
   dashboard panel.
6. **The burst ends before scale-out shows.** The 0.3 s delay keeps 1 worker busy for about 3 min, which leaves enough
   time to watch.
7. **More workers don't speed up the live sites** (shared rate limits, ADR 0011). The report and the video say so, so
   the bonus isn't oversold.

## Changes
- **2026-12-03: implementation (steps 1–8).**
  - **Policy: above max also goes back at once.** The plan only named "below min". A lowered maximum (or a person's
    `--scale 8`) now returns to max on the next poll (`above the maximum of N`), symmetric with min. Part 2 of the demo
    relies on it, so its forced scale-in is immediate and deterministic. Unit-tested (`Above_max_scales_down_at_once`).
  - **Application files split differently:** `AutoscalerOptions.cs`, `AutoscalePolicy.cs` (with `AutoscaleState` and
    `ScalingDecision`) and `AutoscalerStatus.cs` (the status and `ScalingEvent` records and the ports), instead of
    `ScalingDecision.cs` and `IAutoscalerStatusReader.cs`. Two more ports so `AutoscalerService` is unit-testable:
    `IAutoscalerLog` (written by the autoscaler) and `IWorkQueueStats` (implemented by `RabbitMqQueueStats`).
  - **Autoscaler extras:** `ProcessRunner.cs` (`IProcessRunner`, a fixed argument list, no shell, 2 min timeout because
    compose waits for the workers' 30 s drain); single-line console logs with UTC timestamps, so each decision is one
    line; workers counted with `ps --quiet --status running`. A failed reading (queue or docker) skips that poll with a
    warning; a failed scale doesn't advance the state, so it is retried on the next poll (tested).
  - **Infrastructure DI:** `AddAutoscalerInfrastructure()` (Redis, RabbitMQ factory, topology, queue stats, the Redis
    log) shares the Redis/RabbitMQ registration with `AddInfrastructure()`, which now also registers
    `IAutoscalerStatusReader` for the API. `RedisAutoscalerLog` takes a key prefix and TTL so the Redis tests are isolated.
  - **Docker image:** `docker:29.5.2-cli` (the host's engine version), which ships compose plugin v5.1.4.
  - **API and web:** the response's numbers are null when stopped, and the last decisions stay visible after the
    autoscaler stops. The dashboard shows the last 5 of the API's 10 decisions, and hides the panel if `/autoscaler`
    can't be read (the rest of the dashboard still loads). `ApiFactory` gets a `FakeAutoscalerStatus`.
  - **Architecture test:** `Scraper.Application.Tests` references the Autoscaler project to load it; the rule checks that
    it references neither `Scraper.Infrastructure.Browser` nor EF Core/Npgsql/Playwright types.
  - **README:** the new manual step is **16**, not 14 (steps 14 and 15 already existed). Step 9 (8 probe workers) and
    step 14.3 (`workers 4`) now stop and restart the autoscaler around their pinned counts; Troubleshooting and
    Reproducing gained autoscaler rows; step 16 has a small policy flowchart. Architecture "current as of P14".
  - **Demo script:** compose *removes* the containers it scales in, and their logs with them, so part 2 follows every
    worker's log into a temp file (`docker logs -f`) before the forced scale-in. A stopped worker passes when its count
    of "Stopping: finishing the in-flight task first" equals its count of "Finished in-flight task, acked" (both had a
    task in flight in the captured run). New `lib.sh` helpers: `restore_autoscaler`, `worker_count`.
  - **Video script:** target 10:00; the reserve is now the autoscaling segment, and the scaling segment shows the
    autoscaler instead of a manual `--scale`.
  - **Verified:** `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test` with Redis, Postgres and RabbitMQ
    (687 passed; the browser tests were skipped locally, CI runs them); `pnpm lint`, `typecheck`, `test` (110), `build`,
    `check:bundle`, `pnpm e2e` (21 passed, including the new Autoscaling panel test) against the rebuilt stack;
    `scripts/demo-autoscale.sh` PASS (172 s, saved as evidence); `scripts/demo-worker-kill.sh` PASS with the autoscaler
    stopped and restored; `docker compose up -d` from the host left worker-1 in place, reset the count to 1, and the
    autoscaler logged `Scaling worker 1 → 2` within 5 s (done criterion 4); all 10 README diagrams render with
    mermaid-cli 12.0.1; `scripts/build-report.sh` PASS.
  - **Not re-run:** the benchmark and the other demos (`lib.sh` only adds the autoscaler stop/start around their pinned
    counts, the same path `demo-worker-kill.sh` exercised). CI runs when the branch is pushed.
- **2026-12-03: review fixes (branch `p14-review-fixes`, after PR #14 was merged).** A high-effort code review of PR #14
  found 8 issues, all confirmed. For the four with real options, the chosen fix is named:
  - **1. Scale-in window kept across an outside change of the worker count** (important). Chosen: `AutoscaleState`
    remembers the count the window opened at (`WindowWorkers`) and restarts the window when it differs, plus a guard
    that a scale-in target at or above the current count is a hold. Rejected: only the guard (the window could still mix
    readings from two counts), and dropping the window's highest target (loses the hysteresis in ADR 0018). 3 unit tests.
  - **2. Status could expire while the autoscaler was running** (important): only written after a successful poll,
    after the scale command (a scale-in waits up to about 25 s for the drain). Chosen: write it before the command and
    again after a failed poll; the TTL stays 30 s. Rejected: a longer TTL (a real stop would show only after minutes) and
    a separate heartbeat loop (a second timer for a demo feature).
  - **3 and 4. The change was logged before it ran, and a Redis error while recording it skipped the cooldown.**
    Chosen: scale first; only on success advance the state, log `Scaling worker X → Y` and record the decision
    best-effort. Writing the status is best-effort too, so Redis being down never blocks scaling. Rejected: an
    "attempting" plus "done" log pair (more noise, and the demo and README grep the one line). 5 new service tests.
  - **5.** `Autoscaler__ProjectDirectory` was read but not documented: `/project` is now a constant (it is fixed by the
    compose mount), so no new setting is needed.
  - **6.** `demo-autoscale.sh` failed on Python before 3.11 (7 fractional digits): chosen fix, trim to 6 digits in the
    script. Rejected: rounding times in the autoscaler (changes stored values) and requiring Python 3.11 through uv.
  - **7.** The E2E test hard-coded `min 2, max 4`: it now matches any limits.
  - **8.** Restored the `?? throw` indentation in `DependencyInjection.cs`.
  - **Also:** P14's CHANGELOG entries moved under `[P14 · M6] … (PR #14)` and the plan index says PR #14.
  - **Re-run changed the evidence:** `demo-autoscale.sh` PASS (196 s) with `/usr/bin/python3` 3.9.6 first on the PATH.
    This time the scale-in went 4 → 3 → 2, because a reading during the drain still wanted 3. That is the hysteresis
    working as designed. The evidence file, report §6.4's sentence (PDF rebuilt, `build-report.sh` PASS), README step 16
    and the video script now allow for either path.
  - **Verified:** `dotnet test` with Redis, Postgres and RabbitMQ (694 passed; browser tests skipped locally),
    `dotnet format --verify-no-changes`, `pnpm lint`, `typecheck`, `test` (110), and `pnpm e2e` (21 passed) with the rebuilt
    autoscaler image.
