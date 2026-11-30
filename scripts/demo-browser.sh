#!/usr/bin/env bash
# Browser fetcher demo (local, no live site): TestSite's /js pages only get their links when their script runs, so the
# `testsite-browser` site (FetchMode Browser) must render them in headless Chromium. Checks that plain HTTP sees no
# links, that the crawl finds exactly the 5 pages rendering reveals at depth <= 2, that images are blocked, that
# robots.txt still goes over HTTP, that the shared rate limit (5 req/s) holds for navigations, and that a bot
# challenge is dead-lettered, never bypassed. About 30 s.
source "$(dirname "$0")/lib.sh"
trap 'restore_workers 2' EXIT

say "Setup: fresh TestSite log, 2 workers"
ensure_stack
docker compose up -d --no-build --force-recreate testsite >/dev/null 2>&1
wait_until "TestSite up" 60 "curl -sf localhost:8090/ >/dev/null"
workers 2   # recreated: a worker that met a challenge refuses that host until it restarts
bot=$(env_value CRAWLER_USER_AGENT | cut -d/ -f1)
browser_hits() {   # the crawler's requests to the testsite-browser host whose path contains $1
  docker compose logs --no-log-prefix testsite | grep '^HIT ' | awk '$3 == "testsite-browser:8080"' | grep -F -- "$bot" | grep -c -F -- "$1" || true
}

say "Plain HTTP sees no links on /js/1"
check "links in the raw HTML of /js/1" "$(curl -s localhost:8090/js/1 | grep -c 'href="/js/' || true)" "0"

say "Browser crawl of testsite-browser from /js/1 (depth 2)"
job=$(start_crawl "http://testsite-browser:8080/js/1" testsite-browser)
info "job $job"
wait_for_job "$job" 120
check "pages crawled (1 + 2 + 2, found only after rendering)" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$job' and status = 'Succeeded'")" "5"
check "pages per depth" "$(sql "select string_agg(depth || ':' || n, ' ' order by depth) from (select depth, count(*) n from crawl_tasks where crawl_job_id = '$job' group by depth) d")" "0:1 1:2 2:2"
check "fetches recorded as Browser" "$(sql "select count(*) from crawl_tasks t join page_fetches f on f.crawl_task_id = t.id where t.crawl_job_id = '$job' and f.fetch_mode = 'Browser'")" "5"
check "image requests (images are blocked)" "$(browser_hits /js/pixel.png)" "0"
check "robots.txt requests at most 1 (HTTP, cached 24 h in Redis)" "$([ "$(browser_hits /robots.txt)" -le 1 ] && echo yes || echo no)" "yes"
# Like tools/check-rate.sh: the busiest 1-second window. Gaps measured at the server jitter around the 0.2 s token
# spacing (opening a page takes a varying time after the token), so the window is the fair measure.
busiest=$(docker compose logs --no-log-prefix testsite | grep '^HIT ' | awk '$3 == "testsite-browser:8080"' | grep -F -- "$bot" | grep -E ' /js/[0-9]+ ' | python3 -c '
import sys
from datetime import datetime
t = sorted(datetime.fromisoformat(line.split()[1]) for line in sys.stdin)
s = [(x - t[0]).total_seconds() for x in t]
print(max(sum(1 for v in s[i:] if v - start < 1.0) for i, start in enumerate(s)))')
info "navigations in the busiest 1 s window: $busiest (limit 5 req/s; one token per navigation)"
check "navigations within the 5 req/s limit (busiest second <= 5)" "$([ "$busiest" -le 5 ] && echo yes || echo no)" "yes"

say "A bot challenge is dead-lettered, never bypassed"
challenge=$(start_crawl "http://testsite-browser:8080/js/challenge" testsite-browser)
wait_for_job "$challenge" 60
check "challenge task status" "$(sql "select status from crawl_tasks where crawl_job_id = '$challenge'")" "DeadLettered"
check "dead-letter error names the challenge" "$(sql "select count(*) from dead_letter_entries d join crawl_tasks t on t.id = d.crawl_task_id where t.crawl_job_id = '$challenge' and d.last_error like '%Bot challenge%'")" "1"
check "challenge page requested once (no retry)" "$(browser_hits /js/challenge)" "1"
finish
