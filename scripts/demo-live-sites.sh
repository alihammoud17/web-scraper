#!/usr/bin/env bash
# Live demo (not run in CI; P9's done criteria): crawls the three real sites in parallel with 4 workers, from their
# seeded configuration. Each site has its own rate limit, so they don't slow each other down:
#   artifacthub        Browser (Playwright), 0.2 req/s, search pages 1-7 -> 140 packages   about 12.5 min
#   jenkins-community  HTTP, 0.5 req/s, /latest with pagination-aware depth, 600 pages      about 20 min
#   jenkins-io         HTTP, 1 req/s, /doc/ and /blog/, 300 pages                           about 5 min
# Expected: at least 100 valid documents per site, the forum crawl reaches 500+ pages (listing pages at depth 0, topics at
# depth 1), Artifact Hub table blocks and a stars snapshot per package, no bot challenge, no forum user pages (/u/).
# Also samples worker memory and CPU (docker stats) every 30 s. Never run it during an announced Artifact Hub
# maintenance window (docs/compliance/sites.md). About 20-25 minutes.
source "$(dirname "$0")/lib.sh"
trap 'kill "${sampler:-0}" 2>/dev/null || true; restore_workers 2' EXIT

say "Setup: 4 workers"
ensure_stack
workers 4

stats=$(mktemp)
( while true; do
    docker stats --no-stream --format '{{.Name}} {{.MemUsage}} {{.CPUPerc}}' $(docker compose ps -q worker) >> "$stats" 2>/dev/null || true
    sleep 30
  done ) &
sampler=$!

start() { api_curl -sf -X POST localhost:8080/crawls -H 'content-type: application/json' -d "{\"siteId\":\"$1\"}" | python3 -c 'import sys,json; print(json.load(sys.stdin)["jobId"])'; }
say "Start the three crawls (seeded seeds, scopes and budgets)"
hub=$(start artifacthub); forum=$(start jenkins-community); docs=$(start jenkins-io)
info "artifacthub $hub"
info "jenkins-community $forum"
info "jenkins-io $docs"
for job in "$docs" "$hub" "$forum"; do
  wait_for_job "$job" 2400
done
kill "$sampler" 2>/dev/null || true

documents() { sql "select count(distinct d.id) from crawl_tasks t join documents d on d.page_id = t.page_id where t.crawl_job_id = '$1'"; }
fetched() { sql "select count(*) from crawl_tasks where crawl_job_id = '$1' and status = 'Succeeded'"; }
minutes() { sql "select round(extract(epoch from finished_at - started_at) / 60.0, 1) from crawl_jobs where id = '$1'"; }
rejected() { sql "select count(*) from document_rejections r join crawl_tasks t on t.id = r.crawl_task_id where t.crawl_job_id = '$1'"; }

say "Results per site"
for pair in "artifacthub:$hub" "jenkins-community:$forum" "jenkins-io:$docs"; do
  site=${pair%%:*}; job=${pair#*:}
  info "$(printf '%-18s %4s pages fetched, %4s documents, %3s rejections, %s min' "$site" "$(fetched "$job")" "$(documents "$job")" "$(rejected "$job")" "$(minutes "$job")")"
done
check "artifacthub: valid documents >= 100" "$([ "$(documents "$hub")" -ge 100 ] && echo yes || echo "no ($(documents "$hub"))")" "yes"
check "jenkins-community: valid documents >= 100" "$([ "$(documents "$forum")" -ge 100 ] && echo yes || echo "no ($(documents "$forum"))")" "yes"
check "jenkins-io: valid documents >= 100" "$([ "$(documents "$docs")" -ge 100 ] && echo yes || echo "no ($(documents "$docs"))")" "yes"
check "jenkins-community: pages fetched >= 500" "$([ "$(fetched "$forum")" -ge 500 ] && echo yes || echo "no ($(fetched "$forum"))")" "yes"
info "forum pages by depth (listing pages stay at depth 0): $(sql "select string_agg(depth || ': ' || n, ', ' order by depth) from (select depth, count(*) n from crawl_tasks where crawl_job_id = '$forum' and status = 'Succeeded' group by depth) d")"
check "artifacthub: every fetch rendered in the browser" "$(sql "select count(*) from crawl_tasks t join page_fetches f on f.crawl_task_id = t.id where t.crawl_job_id = '$hub' and f.fetch_mode <> 'Browser'")" "0"
check "artifacthub: table blocks (README parameter tables)" "$([ "$(sql "select count(*) from crawl_tasks t join documents d on d.page_id = t.page_id join content_blocks b on b.document_version_id = d.current_version_id where t.crawl_job_id = '$hub' and b.block_type = 'table'")" -gt 0 ] && echo yes || echo no)" "yes"
check "artifacthub: packages without a stars snapshot" "$(sql "select count(*) from crawl_tasks t join documents d on d.page_id = t.page_id where t.crawl_job_id = '$hub' and not exists (select 1 from metrics_snapshots m where m.document_id = d.id and m.stars is not null)")" "0"
check "bot challenges (dead letters naming one)" "$(sql "select count(*) from dead_letter_entries d join crawl_tasks t on t.id = d.crawl_task_id where t.crawl_job_id in ('$hub', '$forum', '$docs') and d.last_error like '%Bot challenge%'")" "0"
check "forum user pages (/u/) crawled" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$forum' and url like '%/u/%'")" "0"
info "dead letters (all sites): $(sql "select count(*) from dead_letter_entries d join crawl_tasks t on t.id = d.crawl_task_id where t.crawl_job_id in ('$hub', '$forum', '$docs')")"
info "rejection reasons:"
sql "select '     ' || p.site_id || ': ' || r.reason || ': ' || count(*) from document_rejections dr join crawl_tasks t on t.id = dr.crawl_task_id
       join pages p on p.id = t.page_id, unnest(dr.reasons) r(reason)
     where t.crawl_job_id in ('$hub', '$forum', '$docs') group by p.site_id, r.reason order by count(*) desc limit 10"
info "top concepts across the three sites (Phase 2 join keys):"
sql "select '     ' || c || ': ' || count(*) from crawl_tasks t join documents d on d.page_id = t.page_id
       join document_versions v on v.id = d.current_version_id, unnest(v.concepts) c
     where t.crawl_job_id in ('$hub', '$forum', '$docs') group by c order by count(*) desc limit 10"

say "Worker resources (docker stats, every 30 s)"
python3 - "$stats" <<'PYEOF'
import sys, re
units = {"B": 1 / 2**20, "KiB": 1 / 1024, "MiB": 1, "GiB": 1024}
rows = {}
for line in open(sys.argv[1]):
    m = re.match(r"(\S+) ([\d.]+)(\w+) / \S+ ([\d.]+)%", line)
    if m:
        name, value, unit, cpu = m.group(1), float(m.group(2)), m.group(3), float(m.group(4))
        rows.setdefault(name, []).append((value * units.get(unit, 1), cpu))
for name, samples in sorted(rows.items()):
    mem = [s[0] for s in samples]; cpu = [s[1] for s in samples]
    print(f"   {name}: memory max {max(mem):.0f} MiB (median {sorted(mem)[len(mem)//2]:.0f}), CPU max {max(cpu):.0f}% (median {sorted(cpu)[len(cpu)//2]:.0f}%), {len(samples)} samples")
PYEOF
info "images (on disk): $(docker image ls --format '{{.Repository}} {{.Size}}' | grep -E '^(web-scraper-worker|scraper-api) ' | tr '\n' ' ')(the worker's base image ships Chromium, Firefox and WebKit)"
finish
