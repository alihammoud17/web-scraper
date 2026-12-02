#!/usr/bin/env bash
# Scaling benchmark for the report (P12): the 585-page tree on testsite-bench (200 req/s, 50 ms latency per page) with
# 1, 2 and 4 workers, <runs> interleaved rounds (1, 2, 4, 1, 2, 4, …), then one politeness run on testsite (5 req/s)
# with 4 workers and the rate proof. Every run is timed from the database (see benchmark-tree.sh).
# Usage: scripts/benchmark-scaling.sh [runs, default 5]   (about 15 minutes for 5 rounds)
# Writes to docs/benchmark/ (replacing an earlier run's files):
#   environment.txt   machine, Docker VM, image ids, commit
#   results.csv       one row per crawl (raw)
#   stats.csv         docker stats every ~2 s, tagged with the run in progress
#   check-rate.txt    tools/check-rate.sh after the politeness run
#   summary.csv, scaling.png   from scripts/benchmark-chart.py (needs uv: https://docs.astral.sh/uv/)
# For quiet numbers: close other apps, keep the Mac on mains power, and don't use it while this runs.
source "$(dirname "$0")/lib.sh"
# Stops the docker stats sampler once. (Never `kill "${sampler:-0}"`: kill 0 signals the whole process group.)
stop_sampler() {
  if [ -n "${sampler:-}" ]; then
    kill "$sampler" 2>/dev/null || true
    wait "$sampler" 2>/dev/null || true
    sampler=""
  fi
}
trap 'stop_sampler; rm -f "${phase_file:-}"; restore_workers 2' EXIT

runs="${1:-5}"
out=docs/benchmark
mkdir -p "$out"
rm -f "$out/results.csv" "$out/stats.csv" "$out/check-rate.txt"

say "Environment"
ensure_stack
{
  echo "date_utc: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "commit: $(git rev-parse --short HEAD)$(git diff --quiet HEAD -- src tools scripts || echo ' (with local changes)')"
  echo "macos: $(sw_vers -productVersion 2>/dev/null || uname -sr)"
  echo "cpu: $(sysctl -n machdep.cpu.brand_string 2>/dev/null || uname -m), $(sysctl -n hw.ncpu 2>/dev/null) cores"
  echo "memory_gb: $(( $(sysctl -n hw.memsize 2>/dev/null || echo 0) / 1024 / 1024 / 1024 ))"
  echo "docker: $(docker info --format 'server {{.ServerVersion}}, VM {{.NCPU}} CPUs, {{.MemTotal}} bytes memory')"
  echo "rounds: $runs (workers 1, 2, 4 interleaved), then 1 politeness run (4 workers, testsite)"
  echo "images:"
  docker compose images 2>/dev/null | sed 's/^/  /' || true
} | tee "$out/environment.txt"

phase_file=$(mktemp)
echo "setup" > "$phase_file"
echo "utc,phase,container,cpu_percent,mem_usage" > "$out/stats.csv"
( while true; do
    phase=$(cat "$phase_file")
    docker stats --no-stream --format '{{.Name}},{{.CPUPerc}},{{.MemUsage}}' 2>/dev/null \
      | sed "s|^|$(date -u +%Y-%m-%dT%H:%M:%SZ),$phase,|" >> "$out/stats.csv" || true
    sleep 1
  done ) &
sampler=$!

failed=0
for run in $(seq 1 "$runs"); do
  for count in 1 2 4; do
    say "Round $run of $runs: $count worker(s), bench"
    echo "bench-w$count-r$run" > "$phase_file"
    BENCH_OUT="$out/results.csv" BENCH_RUN="$run" scripts/benchmark-tree.sh "$count" bench | grep -E 'ok |FAIL|BENCH|RESULT' || failed=$((failed + 1))
    echo "idle" > "$phase_file"
  done
done

say "Politeness run: 4 workers on testsite (5 req/s), fresh TestSite log"
docker compose up -d --no-build --force-recreate testsite >/dev/null 2>&1
wait_until "TestSite listening" 60 "docker compose logs testsite 2>&1 | grep -q 'Now listening'"
echo "polite-w4-r1" > "$phase_file"
BENCH_OUT="$out/results.csv" BENCH_RUN=1 scripts/benchmark-tree.sh 4 testsite | grep -E 'ok |FAIL|BENCH|RESULT' || failed=$((failed + 1))
echo "idle" > "$phase_file"
stop_sampler
tools/check-rate.sh | tee "$out/check-rate.txt" || failed=$((failed + 1))

say "Summary and chart"
uv run scripts/benchmark-chart.py "$out"
check "benchmark runs and rate proof that failed" "$failed" "0"
check "rows in results.csv (runs × 3 + 1)" "$(($(wc -l < "$out/results.csv") - 1))" "$((runs * 3 + 1))"
finish
