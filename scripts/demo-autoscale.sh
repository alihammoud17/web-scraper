#!/usr/bin/env bash
# Scenario (P14): the autoscaler follows the work queue. Part 1: a 585-page crawl fills the queue, the workers scale
# out from 2 to 4, the queue drains, and after the scale-in delay they scale back to 2, with nothing lost or duplicated.
# Part 2: the safe scale-in proof. While a crawl runs on 4 workers, the autoscaler is recreated with a maximum of 2:
# it stops 2 workers with tasks in flight. Each one finishes and acks its task (SIGTERM, graceful drain), so the crawl
# completes with every task run exactly once.
# Short demo settings: cooldown 10 s, scale-in delay 20 s, 20 waiting tasks per worker (defaults: 30 s, 60 s, 20).
source "$(dirname "$0")/lib.sh"
demo_env=(AUTOSCALER_COOLDOWN_SECONDS=10 AUTOSCALER_SCALE_IN_DELAY_SECONDS=20 AUTOSCALER_MESSAGES_PER_WORKER=20)
logs_dir=$(mktemp -d)
trap 'kill $(jobs -p) 2>/dev/null || true; rm -rf "$logs_dir"; restore_workers 2' EXIT

# autoscaler_json → GET /autoscaler as JSON (viewer endpoint; the admin token works too).
autoscaler_json() { api_curl -sf localhost:8080/autoscaler; }

# decisions_since <iso time> <python condition on d> → how many decisions after that time match.
decisions_since() {
  autoscaler_json | python3 -c '
import json, re, sys
from datetime import datetime
# .NET writes 7 fractional digits; Python before 3.11 parses at most 6.
parse = lambda t: datetime.fromisoformat(re.sub(r"(\.\d{6})\d+", r"\1", t))
since = parse(sys.argv[1])
decisions = [d for d in json.load(sys.stdin)["recentDecisions"] if parse(d["at"]) >= since]
print(sum(1 for d in decisions if eval(sys.argv[2])))' "$1" "$2"
}

job_checks() {
  local job=$1 total=$2
  check "job status" "$(job_status "$job")" "Completed"
  check "tasks" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job'")" "$total"
  check "tasks succeeded" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job' and status = 'Succeeded'")" "$total"
  check "fetch rows (one per task, none duplicated)" "$(sql "select count(*) from page_fetches f join crawl_tasks t on t.id = f.crawl_task_id where t.crawl_job_id = '$job'")" "$total"
  check "duplicate URLs in the job" "$(sql "select count(*) - count(distinct url) from crawl_tasks where crawl_job_id = '$job'")" "0"
  check "every task ran once (max attempt count)" "$(sql "select max(attempt_count) from crawl_tasks where crawl_job_id = '$job'")" "1"
}

say "Setup: 2 fresh workers, the autoscaler with demo settings (cooldown 10 s, scale-in delay 20 s, 20 per worker)"
ensure_stack
workers 2
since=$(date -u +%Y-%m-%dT%H:%M:%S+00:00)
restore_autoscaler "${demo_env[@]}"
wait_until "autoscaler running" 60 "[ \"\$(autoscaler_json | python3 -c 'import sys,json; print(json.load(sys.stdin)[\"state\"])')\" = running ]"
check "workers at the start" "$(worker_count)" "2"

say "Part 1: crawl the 585-page tree on testsite-bench, 0.3 s per page"
key="a$(date +%s)"
job=$(start_crawl "http://testsite-bench:8080/delay/300/tree/$key" testsite-bench)
info "job $job"
peak=2
until [ "$(job_status "$job")" = Completed ]; do
  n=$(worker_count); (( n > peak )) && peak=$n
  ready=$(curl -sf localhost:8080/health | python3 -c 'import sys,json; print(json.load(sys.stdin)["queueLength"])')
  info "$(date -u +%H:%M:%S)  queue $ready ready, $n workers"
  sleep 5
done
check "peak workers during the crawl" "$peak" "4"
job_checks "$job" 585

say "Queue drained: wait for the scale-in (20 s delay, then the workers' graceful stop)"
wait_until "back to 2 workers" 120 "[ \$(worker_count) -eq 2 ]"
check "workers after the scale-in delay" "$(worker_count)" "2"
info "autoscaler log:"
docker compose logs --no-log-prefix autoscaler 2>&1 | grep "Scaling worker" | sed 's/^/     /'
check "scale-out logged (Scaling worker 2 → 3 or 4)" "$(( $(docker compose logs autoscaler 2>&1 | grep -cE 'Scaling worker 2 → [34]') >= 1 ))" "1"
check "scale-in logged (Scaling worker … → 2)" "$(( $(docker compose logs autoscaler 2>&1 | grep -cE 'Scaling worker [34] → 2') >= 1 ))" "1"
check "GET /autoscaler: a scale-out decision" "$(( $(decisions_since "$since" 'd["to"] > d["from"]') >= 1 ))" "1"
check "GET /autoscaler: a scale-in decision to 2" "$(( $(decisions_since "$since" 'd["to"] == 2 and d["from"] > 2') >= 1 ))" "1"

say "Part 2: scale in under load (the autoscaler is recreated with AUTOSCALER_MAX_WORKERS=2 while 4 workers crawl)"
key="u$(date +%s)"
job=$(start_crawl "http://testsite-bench:8080/delay/300/tree/$key" testsite-bench)
info "job $job"
wait_until "4 workers" 120 "[ \$(worker_count) -eq 4 ]"
wait_until "4 workers consuming" 60 "[ \$(docker compose logs worker 2>&1 | grep -c 'Consuming crawl.tasks') -ge 4 ]"
# Follow every worker's log into a file: compose removes the containers it scales in, and their logs with them.
for container in $(docker compose ps -q worker); do
  docker logs -f "$container" >"$logs_dir/$container.log" 2>&1 &
done
sleep 3
in_progress=$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job' and status = 'InProgress'")
info "$in_progress tasks in progress, $(sql "select count(*) from crawl_tasks where crawl_job_id = '$job' and status = 'Queued'") queued; recreating the autoscaler with max 2"
restore_autoscaler "${demo_env[@]}" AUTOSCALER_MAX_WORKERS=2
wait_until "down to 2 workers" 120 "[ \$(worker_count) -eq 2 ]"
check "workers after the forced scale-in" "$(worker_count)" "2"
sleep 2
stopped=0 drained=0
for file in "$logs_dir"/*.log; do
  container=$(basename "$file" .log)
  docker inspect "$container" >/dev/null 2>&1 && continue   # still running
  stopped=$((stopped + 1))
  busy=$(grep -c "Stopping: finishing the in-flight task first" "$file" || true)
  acked=$(grep -c "Finished in-flight task, acked" "$file" || true)
  info "stopped worker ${container:0:12}: in flight at SIGTERM: $busy, finished and acked: $acked"
  [ "$busy" = "$acked" ] && drained=$((drained + 1))
done
check "workers stopped by the scale-in" "$stopped" "2"
check "stopped workers that finished their in-flight task" "$drained" "2"
wait_for_job "$job" 300
job_checks "$job" 585
check "autoscaler logged the forced scale-in" "$(docker compose logs autoscaler 2>&1 | grep -c 'Scaling worker 4 → 2: above the maximum of 2')" "1"
finish
