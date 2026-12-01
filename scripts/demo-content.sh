#!/usr/bin/env bash
# Live demo (not run in CI): crawl jenkins.io from the Pipeline book (1 req/s, the site's budget of 300 pages, about
# 5 minutes) and the Jenkins community forum from its first two listing pages (0.5 req/s), in parallel (each site has
# its own rate limit). Since P9 the forum's listing pages don't add depth, so a forum crawl pages on to its 600-page
# budget (20 minutes, see scripts/demo-live-sites.sh); this quick demo cancels the forum job once it holds 40 topics.
# Expected: at least 20 valid jenkins.io documents with table and code blocks, at least 40 forum topics with likes/replies
# snapshots, no user pages (/u/) crawled, no image URLs in any block, and few or no rejections (their reasons are printed).
source "$(dirname "$0")/lib.sh"
trap 'restore_workers 2' EXIT

say "Setup: 2 workers"
ensure_stack
workers 2

start() {
  api_curl -sf -X POST localhost:8080/crawls -H 'content-type: application/json' -d "$1" \
    | python3 -c 'import sys,json; print(json.load(sys.stdin)["jobId"])'
}
say "Start both crawls (live sites)"
docs=$(start '{"siteId":"jenkins-io","seeds":["https://www.jenkins.io/doc/book/pipeline/"]}')
forum=$(start '{"siteId":"jenkins-community","seeds":["https://community.jenkins.io/latest","https://community.jenkins.io/latest?no_definitions=true&page=2"]}')
info "jenkins-io job $docs, jenkins-community job $forum"
count_docs() { sql "select count(distinct d.id) from crawl_tasks t join documents d on d.page_id = t.page_id where t.crawl_job_id = '$1'"; }
wait_until "40 forum topics stored" 900 "[ \"\$(count_docs $forum)\" -ge 40 ]"
# A cancelled job's remaining tasks are skipped without a request (ProcessCrawlTask); in-flight ones finish normally.
sql "update crawl_jobs set status = 'Cancelled', finished_at = now() where id = '$forum' and status in ('Pending', 'Running')" >/dev/null
info "forum job cancelled after its sample (the full crawl is demo-live-sites.sh)"
wait_for_job "$docs" 900

rejections() { sql "select count(*) from document_rejections r join crawl_tasks t on t.id = r.crawl_task_id where t.crawl_job_id = '$1'"; }
blocks_of() {   # blocks_of <job> <extra where clause>
  sql "select count(*) from crawl_tasks t join documents d on d.page_id = t.page_id join content_blocks b on b.document_version_id = d.current_version_id
       where t.crawl_job_id = '$1' and $2"
}

say "Results"
n_docs=$(count_docs "$docs"); n_forum=$(count_docs "$forum")
info "jenkins-io: $(sql "select count(*) from crawl_tasks where crawl_job_id = '$docs'") pages crawled, $n_docs documents, $(rejections "$docs") rejections"
info "jenkins-community: $(sql "select count(*) from crawl_tasks where crawl_job_id = '$forum'") pages crawled, $n_forum documents, $(rejections "$forum") rejections"
check "jenkins.io documents ≥ 20" "$([ "$n_docs" -ge 20 ] && echo yes || echo "no ($n_docs)")" "yes"
check "jenkins.io table blocks > 0" "$([ "$(blocks_of "$docs" "b.block_type = 'table'")" -gt 0 ] && echo yes || echo no)" "yes"
check "jenkins.io code blocks > 0" "$([ "$(blocks_of "$docs" "b.kind = 'Code'")" -gt 0 ] && echo yes || echo no)" "yes"
info "forum pages by depth (listing pages stay at depth 0): $(sql "select string_agg(depth || ': ' || n, ', ' order by depth) from (select depth, count(*) n from crawl_tasks where crawl_job_id = '$forum' and status = 'Succeeded' group by depth) d")"
check "forum topics ≥ 40" "$([ "$n_forum" -ge 40 ] && echo yes || echo "no ($n_forum)")" "yes"
check "forum metrics snapshots with replies (one per topic)" \
  "$(sql "select count(*) from metrics_snapshots m join crawl_tasks t on t.id = m.crawl_task_id where t.crawl_job_id = '$forum' and m.replies is not null")" "$n_forum"
check "user pages (/u/) crawled" "$(sql "select count(*) from crawl_tasks where crawl_job_id = '$forum' and url like '%/u/%'")" "0"
# Image URLs, not file names: the Badge plugin's docs legitimately mention icons such as 'completed.gif' in text and code.
image_url='https?://[^[:space:]"]+\.(png|jpe?g|gif|svg)'
check "blocks with an image URL" "$(blocks_of "$docs" "(b.text ~* '$image_url' or b.rows::text ~* '$image_url')") / $(blocks_of "$forum" "(b.text ~* '$image_url')")" "0 / 0"
info "rejection reasons (selector breakage shows up here):"
sql "select '     ' || r.reason || ': ' || count(*) from document_rejections, unnest(reasons) r(reason)
     where crawl_task_id in (select id from crawl_tasks where crawl_job_id in ('$docs', '$forum')) group by r.reason order by count(*) desc"
info "top concepts (Phase 2 join keys):"
sql "select '     ' || c || ': ' || count(*) from crawl_tasks t join documents d on d.page_id = t.page_id
       join document_versions v on v.id = d.current_version_id, unnest(v.concepts) c
     where t.crawl_job_id in ('$docs', '$forum') group by c order by count(*) desc limit 10"
finish
