#!/usr/bin/env bash
# Benchmark: crawl the 585-page TestSite tree (branch 8, depth 3).
# Usage: scripts/benchmark-tree.sh [workers, default 4] [profile: testsite (default) | bench]
#   testsite  http://testsite:8080/tree/…, 5 req/s: the shared rate limit, not the worker count, sets the pace
#             (about 2 minutes at about 4.8 pages/s, whatever the number of workers).
#   bench     http://testsite-bench:8080/delay/50/tree/…, the same container under its benchmark alias (200 req/s),
#             with 50 ms of simulated latency per page like a real site. The limit doesn't bind, so pages/s
#             shows what more workers add: compare `benchmark-tree.sh 1 bench` with `benchmark-tree.sh 4 bench`.
# Expected: 585 pages, every task succeeded, no duplicate URLs, tasks or fetches.
source "$(dirname "$0")/lib.sh"
trap 'restore_workers 2' EXIT

count="${1:-4}"
profile="${2:-testsite}"
key="b$(date +%s)"
case "$profile" in
  testsite) site="testsite"; seed="http://testsite:8080/tree/$key"; limit="5 req/s" ;;
  bench) site="testsite-bench"; seed="http://testsite-bench:8080/delay/50/tree/$key"; limit="200 req/s, 50 ms latency per page" ;;
  *) echo "Unknown profile '$profile' (use testsite or bench)" >&2; exit 2 ;;
esac

say "Setup: $count worker(s), profile $profile ($site, $limit)"
ensure_stack
workers "$count"

say "Crawl $seed (585 pages)"
job=$(start_crawl "$seed" "$site")
started=$(date +%s)
wait_for_job "$job" 900
elapsed=$(( $(date +%s) - started ))
check "job status" "$(job_status "$job")" "Completed"
check "tasks" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job'")" "585"
check "tasks succeeded" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job' and status = 'Succeeded'")" "585"
check "duplicate URLs in the job" "$(sql "select count(*) - count(distinct url) from crawl_tasks where crawl_job_id = '$job'")" "0"
check "fetch rows (one per task)" "$(sql "select count(*) from page_fetches f join crawl_tasks t on t.id = f.crawl_task_id where t.crawl_job_id = '$job'")" "585"
rate=$(python3 -c "print(f'{585 / max($elapsed, 1):.2f}')")
info "$elapsed s for 585 pages = $rate pages/s (site limit: $limit)"
info "tasks per worker: $(docker compose logs worker 2>&1 | grep "Processing task .*/tree/$key" | cut -d' ' -f1 | sort | uniq -c | tr '\n' ' ')"
info "BENCH profile=$profile workers=$count seconds=$elapsed pages_per_s=$rate"
finish
