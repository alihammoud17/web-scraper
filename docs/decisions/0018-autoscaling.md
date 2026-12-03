# ADR 0018: Autoscale the workers from the queue length with Docker Compose

**Status:** Accepted (2026-12-03, P14).

## Context
The brief's bonus asks for autoscaling on queue length. Until P14 the worker count was whatever `docker compose up`
started (1) or a person set with `--scale`, while the docs and the video assumed 2. The stack runs on Docker Compose on
one machine; there is no Kubernetes or Swarm. Workers already stop gracefully: on SIGTERM they take no new task, finish
and ack the current one (P5, ADR 0012), and every write is idempotent (ADR 0010), so a task cut off is redelivered, not
lost. The work queue's ready-message count is already read for `/health` (`RabbitMqQueueStats`, an AMQP passive declare).

## Decision
A small **autoscaler container** (`src/Scraper.Autoscaler`, compose service `autoscaler`) that every 5 s reads the ready
messages in `crawl.tasks` and the running workers, decides a target with a pure policy, and applies it by running
**`docker compose up -d --no-build --no-deps --no-recreate --scale worker=N worker`** through the mounted Docker socket.

1. **Scaling through the Compose CLI.** It is exactly the command the README gives a person. Compose keeps container
   numbering, labels, network aliases and environment from the one compose file (mounted read-only at `/project`, with
   `.env`). On scale-in it stops the highest-numbered workers with `stop_grace_period: 30s`, which means SIGTERM and the
   graceful drain. `--no-recreate` leaves running workers alone, `--no-deps` and `--no-build` keep the command to the
   worker containers. The project name comes from the autoscaler's own `com.docker.compose.project` label.
2. **The socket's cost, accepted with limits.** Access to `/var/run/docker.sock` is root on the host: anything holding it
   can start a privileged container that mounts `/`. Any way of scaling containers from inside Compose needs it. Limits:
   only the autoscaler gets the socket; it publishes no port and takes no input from the network; the API and the
   dashboard only read its status from Redis; its one command is fixed and only N varies, clamped to min..max; it never
   fetches target sites; the repository is mounted read-only. The container runs as root because the socket's group
   differs between Docker Desktop and Linux hosts. **This is fine for a local demo, not for a shared host.**
3. **Queue depth = ready messages** (`RabbitMqQueueStats`, now behind `IWorkQueueStats`): the same number the dashboard
   shows, no second protocol or credential. In-flight (unacked) and retry-tier messages aren't counted: they don't need
   new capacity, and scale-in waits for in-flight tasks anyway.
4. **The policy** (`AutoscalePolicy`, unit-tested): wanted = clamp(ceil(ready / messages per worker), min, max). Scale
   out to it on a single reading. Scale in only after a lower count has been wanted for the whole scale-in delay, and
   then to the highest count wanted in that window (hysteresis, like the Kubernetes HPA's scale-down window). No change
   within the cooldown of the last one. Outside min..max (a crashed worker, a lowered maximum) it goes back inside at
   once.
5. **Decisions in Redis:** `autoscaler:status` (JSON, 30 s TTL, refreshed every poll: expired means stopped) and
   `autoscaler:decisions` (the last 20). `GET /autoscaler` (viewer) and the dashboard's Autoscaling panel read them. The
   full history is the autoscaler's log, one line per change.
6. **Defaults: min 2, max 4, 20 ready messages per worker, cooldown 30 s, scale-in delay 60 s** (`AUTOSCALER_*`). Min 2
   makes the documented "two workers" true and keeps a spare if one crashes. Max 4 is the largest count the P12 benchmark
   measured, and each worker may start a Chromium.

## Rejected alternatives
- **Docker Engine API (Docker.DotNet).** It has no "scale" outside Swarm: scale-out would mean cloning a worker's image,
  environment, labels, container number and network aliases by hand, which reimplements Compose and can drift from the
  compose file. It needs the same socket.
- **A socket proxy (docker-socket-proxy).** Compose needs the container, network and image endpoints, so the proxy would
  block almost nothing and add a container.
- **The RabbitMQ management HTTP API for the queue depth.** It also gives unacked counts, but makes the management
  plugin a runtime dependency and adds an HTTP client and credentials path.
- **Separate up and down thresholds per worker (a value band).** A second number to tune, and it still flaps when the
  queue hovers at the lower edge; the time-based scale-in window handles a crawl's dips between bursts.
- **A Postgres table for decisions.** Durable history nobody asked for, and Postgres would become a dependency of the
  autoscaler.
- **Min 1.** `docker compose up` would keep one worker, contradicting the docs and leaving no spare.

## Consequences
- `docker compose up` alone starts the autoscaler, which brings the workers to 2 within about 10 s.
- A manual `--scale` holds only while the autoscaler is stopped (`docker compose stop autoscaler`). A host
  `docker compose up -d` resets the workers to 1 until the next poll. The demo scripts and the benchmark stop the
  autoscaler while they pin a count (`scripts/lib.sh`) and start it again afterwards.
- Workers scaled out by the autoscaler get the settings from `.env`, not from the shell that ran `docker compose up`.
- A task longer than the worker's 20 s drain window is cut off at scale-in; it stays unacked and is redelivered, so
  it isn't lost (the stores are idempotent).
- More workers don't speed up the live sites: their shared rate limits (ADR 0011) are already used up by 1–2 workers
  (P12). Autoscaling pays off on a site that allows more, like `testsite-bench`.
- Evidence: `scripts/demo-autoscale.sh` (scale out, drain, scale in; scale-in under load with every task run once),
  captured in `docs/report/evidence/demo-autoscale.txt`.

## Notes
- **2026-12-03 (P14 review fixes): status and changes made more robust.** The status is written before the scale
  command and again after a failed poll, so a scale-in that waits for the workers' drain, or a short broker or Docker
  failure, no longer lets the 30 s TTL expire. "Stopped" on the dashboard now means the process stopped. A change only
  counts (log line, cooldown, decision) once the command succeeded. The scale-in window restarts when the worker count
  changes outside the autoscaler. The decisions and defaults above are unchanged.
