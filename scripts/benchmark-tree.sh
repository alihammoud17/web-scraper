#!/usr/bin/env bash
# Benchmark: crawl the 585-page TestSite tree (branch 8, depth 3).
# Usage: scripts/benchmark-tree.sh [workers, default 4] [profile: testsite (default) | bench]
#   testsite  http://testsite:8080/tree/…, 5 req/s: the shared rate limit, not the worker count, sets the pace
#             (about 2 minutes at about 4.8 pages/s, whatever the number of workers).
#   bench     http://testsite-bench:8080/delay/50/tree/…, the same container under its benchmark alias (200 req/s),
#             with 50 ms of simulated latency per page like a real site. The limit doesn't bind, so pages/min
#             shows what more workers add: compare `benchmark-tree.sh 1 bench` with `benchmark-tree.sh 4 bench`.
# After the workers are (re)started, a 9-page warm-up crawl (not measured) warms up the JIT and the connection pools.
# Timing comes from the database (P12), not the wall clock:
#   span_s             last page_fetches.fetched_at (taken when a response arrives) − crawl_jobs.started_at (POST /crawls)
#   pages_per_min      60 × 585 / span_s
#   job_s              crawl_jobs.finished_at − started_at (cross-check: also covers the last commit)
#   cycle_ms           span_s × workers / 585: the time one worker spends per page. Above the 50 ms latency (bench) is
#                      the overhead per page (queue, extraction, database commit); if it grows with the worker count,
#                      the workers contend for something (database, CPU). (crawl_tasks.completed_at can't measure the
#                      post-fetch work: a successful task's completed_at is its fetch time.)
# With BENCH_OUT=<file.csv> each run appends one CSV row (header written once); BENCH_RUN=<n> numbers the run.
# Expected: 585 pages, every task succeeded, no duplicate URLs, tasks or fetches.
source "$(dirname "$0")/lib.sh"
trap 'restore_workers 2' EXIT

count="${1:-4}"
profile="${2:-testsite}"
key="b$(date +%s)"
case "$profile" in
  testsite) site="testsite"; base="http://testsite:8080"; limit="5 req/s" ;;
  bench) site="testsite-bench"; base="http://testsite-bench:8080/delay/50"; limit="200 req/s, 50 ms latency per page" ;;
  *) echo "Unknown profile '$profile' (use testsite or bench)" >&2; exit 2 ;;
esac
seed="$base/tree/$key"

say "Setup: $count worker(s), profile $profile ($site, $limit)"
ensure_stack
workers "$count"

say "Warm-up crawl (9 pages, not measured)"
warmup=$(start_crawl "$base/tree/w$key?depth=1" "$site")
wait_for_job "$warmup" 300
check "warm-up job status" "$(job_status "$warmup")" "Completed"

say "Crawl $seed (585 pages)"
job=$(start_crawl "$seed" "$site")
wait_for_job "$job" 900
check "job status" "$(job_status "$job")" "Completed"
check "tasks" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job'")" "585"
check "tasks succeeded" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job' and status = 'Succeeded'")" "585"
check "duplicate URLs in the job" "$(sql "select count(*) - count(distinct url) from crawl_tasks where crawl_job_id = '$job'")" "0"
check "fetch rows (one per task)" "$(sql "select count(*) from page_fetches f join crawl_tasks t on t.id = f.crawl_task_id where t.crawl_job_id = '$job'")" "585"

metrics=$(sql "
  select round(extract(epoch from max(f.fetched_at) - j.started_at)::numeric, 3),
         round(extract(epoch from j.finished_at - j.started_at)::numeric, 3)
  from crawl_jobs j
  join crawl_tasks t on t.crawl_job_id = j.id
  join page_fetches f on f.crawl_task_id = t.id
  where j.id = '$job'
  group by j.started_at, j.finished_at")
IFS='|' read -r span job_s <<< "$metrics"
read -r rate cycle <<< "$(python3 -c "import sys; s = float(sys.argv[1] or 0); print(f'{60 * 585 / s:.1f} {1000 * s * int(sys.argv[2]) / 585:.1f}' if s > 0 else '0 0')" "${span:-}" "$count")"
per_worker=$(docker compose logs worker 2>&1 | grep "Processing task .*/tree/$key" | cut -d' ' -f1 | sort | uniq -c | awk '{printf "%s%s=%s", sep, $2, $1; sep=";"}')
info "$span s from the job's start to its last fetch for 585 pages = $rate pages/min (site limit: $limit)"
info "job start to finish: $job_s s; time per page per worker: $cycle ms"
info "tasks per worker: $per_worker"
info "BENCH profile=$profile workers=$count span_s=$span pages_per_min=$rate"

if [ -n "${BENCH_OUT:-}" ]; then
  [ -s "$BENCH_OUT" ] || echo "utc,profile,workers,run,job_id,pages,span_s,pages_per_min,job_s,cycle_ms,passed,tasks_per_worker" > "$BENCH_OUT"
  passed=$([ "$FAILURES" -eq 0 ] && echo true || echo false)
  echo "$(date -u +%Y-%m-%dT%H:%M:%SZ),$profile,$count,${BENCH_RUN:-1},$job,585,$span,$rate,$job_s,$cycle,$passed,$per_worker" >> "$BENCH_OUT"
fi
finish
