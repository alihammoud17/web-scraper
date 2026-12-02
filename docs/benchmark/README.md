# Scaling benchmark (P12)

*Measured on 2026-12-02 at commit `3d24aca`. Raw data is in this folder. To reproduce it, run
`scripts/benchmark-scaling.sh` (README, "Reproducing the results").*

![Time and throughput against the worker count](scaling.png)

## Results
Every run crawled the same **585-page tree** (branch 8, depth 3). Each run used a new key, so it had a new job, new
URLs, a fresh seen set and a fresh budget. Every run passed its checks: 585/585 tasks succeeded, 0 duplicate URLs and
585 fetch rows.

| Profile | Workers | Runs | Time (s), mean ± SD | min–max (s) | Pages/min, mean ± SD | Speedup | Efficiency | Time per page per worker |
|---|---|---|---|---|---|---|---|---|
| `testsite-bench` (200 req/s, 50 ms latency) | 1 | 5 | **37.34 ± 0.11** | 37.25–37.53 | **940 ± 3** | 1.00 | 1.00 | 63.8 ms |
| | 2 | 5 | **17.83 ± 0.09** | 17.73–17.96 | **1969 ± 10** | 2.09 | 1.05 | 60.9 ms |
| | 4 | 5 | **8.73 ± 0.10** | 8.57–8.80 | **4023 ± 44** | 4.28 | 1.07 | 59.7 ms |
| `testsite` (5 req/s, politeness run) | 4 | 1 | **120.72** | | **291** | | | 825 ms |

- **Speedup** is mean time(1) / mean time(N); **efficiency** is speedup / N.
- **Time per page per worker** is time × N / 585. On the bench profile, everything above the 50 ms simulated
  latency is overhead per page: getting the message, the rate-limit token, parsing, extraction and the database
  commit.
- **Politeness run:** `tools/check-rate.sh` passed (`check-rate.txt`). It saw at most 5 requests in any 1 s window,
  49 in any 10 s window, and an average of 4.794 req/s against the limit of 5.
- **Mean CPU** while each configuration ran (`summary.csv`, from `stats.csv`; 100 % = one of the Docker VM's 4
  CPUs):

  | Workers | All workers | Postgres | RabbitMQ | Redis | TestSite |
  |---|---|---|---|---|---|
  | 1 | 19 % | 7 % | 6 % | 1 % | 2 % |
  | 2 | 36 % | 8 % | 5 % | 1 % | 2 % |
  | 4 | 88 % | 7 % | 6 % | 1 % | 2 % |

- **Memory:** a worker's median was 84–99 MiB. These workers only make HTTP requests, so Chromium never starts.

## Where the speedup flattens, and why
**Up to 4 workers it doesn't flatten on `testsite-bench`.** Scaling is linear, and slightly better than linear
(efficiency 1.05–1.07).
- **Why linear:** a worker handles one task at a time (RabbitMQ prefetch 1), so its throughput is 1 / (latency +
  overhead). The overhead per page is 10–14 ms, against 50 ms of waiting for the site. Workers spend most of their
  time waiting, and N workers wait in parallel.
- **No contention:** the overhead per page **shrinks** as workers are added (13.8 → 10.9 → 9.7 ms), so nothing is
  contended at 4 workers.
- **Why slightly better than linear: not measured.** My hypothesis is that a lone worker leaves the VM mostly idle,
  and waking idle vCPUs adds a little latency to each step. More load keeps them awake. The effect is about
  4 ms per page; the run-to-run spread is at most 0.3 s.

Each of the four suspected limits, with what this benchmark shows:

1. **The rate limit is the limit that binds first, and it's the one that matters on real sites.**
   - On `testsite`, 4 workers reach 291 pages/min, about 97 % of the site's 300 pages/min (5 req/s). One worker alone
     could do about 940 pages/min, so with the limit binding, extra workers add nothing. The Redis token bucket is
     shared by all workers (`check-rate.txt`).
   - On `testsite-bench` the cap is 200 req/s = 12,000 pages/min. At about 60 ms per page per worker, that would bind
     at about **12 workers**. This is an extrapolation, not a measurement.
   - The real sites run at 1, 0.5 and 0.2 req/s (`docs/compliance/sites.md`). There, one or two workers already reach
     the limit. More workers only help when several sites are crawled at once, because each site has its own bucket.
2. **Database writes don't limit it up to 4 workers.**
   - Postgres stays at 7–8 % CPU whatever the worker count.
   - The overhead per page, which includes each task's commit, goes down.
   - Each task writes one transaction (page, fetch, links, content, child tasks, using `INSERT … ON CONFLICT`), so
     Postgres load grows with throughput. With content-heavy pages it would grow faster than with these small tree
     pages.
3. **The Mac's CPU is the next limit after the rate limit.**
   - Docker Desktop's VM has **4 CPUs and 7.7 GiB** (`environment.txt`), not the Mac's 10 cores and 32 GB.
   - At 4 workers, the workers use 88 % of one CPU (about 22 % each), and the rest of the stack uses about 16 %.
   - A rough linear projection puts the VM's 400 % at about **17 workers**. Above that, workers would compete for CPU
     with Postgres, RabbitMQ and TestSite, which all share the same VM.
   - The benchmark target also runs on the same machine. A real crawl's targets would not take crawler CPU.
4. **Playwright's cost was not measured here.** The benchmark is HTTP only. P9's live measurements (P9 plan, Changes):
   - A Chromium worker's memory was about 280 MiB at the median and up to 463 MiB, against 84–99 MiB for the HTTP
     workers here.
   - One Artifact Hub navigation makes **13–33 requests** (the app plus its API calls), against 1 for an HTTP fetch.
     That's why that site runs at 0.2 req/s.
   - So rendering workers hit the VM's memory (7.7 GiB / about 0.3–0.5 GiB each) and the site's limit long before
     they hit the queue or the database. Per page, rendering costs seconds, not milliseconds.

## Method
- **Workload:** `http://testsite-bench:8080/delay/50/tree/<key>`.
  - It's the TestSite container under its benchmark alias, with its own 200 req/s limit and its own token bucket.
  - The `/delay/50/` prefix waits 50 ms before serving each page, and relative links keep the prefix.
- **Order:** 5 rounds of 1, 2 and 4 workers, interleaved, so slow drift such as a growing database spreads over all
  configurations.
  - Before each run, the workers are recreated (`docker compose up --scale worker=N --force-recreate`).
  - Then a 9-page warm-up crawl, not measured, warms up the JIT and the connection pools.
- **Timing from the database** (`scripts/benchmark-tree.sh`):
  - time = the job's last `page_fetches.fetched_at` (taken when the response arrives) − `crawl_jobs.started_at`
    (taken at `POST /crawls`);
  - pages/min = 60 × 585 / time;
  - cross-check: `finished_at − started_at` (`job_s` in `results.csv`) is at most 8 ms longer in every run.
- **Politeness run:** one run with 4 workers on `testsite` (5 req/s), after recreating TestSite so its request log
  is fresh, then `tools/check-rate.sh`.
- **Summary:** `scripts/benchmark-chart.py` computes the mean, sample SD, min–max, speedup and efficiency.

## Threats to validity
- **One machine:** the crawler, Postgres, RabbitMQ, Redis and the target site share one Docker VM with 4 CPUs. This
  measures horizontal scaling of the workers, not a cluster of separate machines.
- **Simulated latency:**
  - It's a constant 50 ms, with no jitter or bandwidth limit, and the tree's pages are small.
  - Real latency is usually higher, which makes scaling *more* linear (the fixed overhead is a smaller share).
  - Larger pages would add parse and extraction CPU, so a CPU limit would come earlier.
- **Small sample:** 5 runs per configuration and 1 politeness run. The spread is tiny (SD ≤ 0.11 s), but no
  significance test was run.
- **Ramp-up:** the tree starts with 1 page, then 8, so for the first few hundred milliseconds some workers have
  nothing to do. That penalises 4 workers slightly and doesn't explain the better-than-linear result.
- **Growing database:** it grew to about 13,000 pages over the session (trials included). The interleaved order spreads that effect.
- **Background load:** macOS background load and thermal state aren't controlled beyond closing other apps.
- **Timing definition:** it leaves out the last commit and ack (≤ 8 ms, as `job_s` shows).
- **HTTP only:** the browser path is argued from P9's measurements, not benchmarked.

## Files
| File | Contents |
|---|---|
| `results.csv` | One row per crawl: profile, workers, round, job id, time, pages/min, `job_s`, time per page per worker, tasks per worker |
| `summary.csv` | Per configuration: n, mean, SD, min–max, speedup, efficiency, mean CPU per service |
| `stats.csv` | `docker stats` about every 2 s, tagged with the run in progress (`bench-w4-r2`, `polite-w4-r1`, `idle`) |
| `check-rate.txt` | The rate proof after the politeness run |
| `environment.txt` | Date, commit, macOS, CPU, Docker VM CPUs and memory |
| `scaling.png` | The chart above |
