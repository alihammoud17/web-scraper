#!/usr/bin/env bash
# Scenario: content versioning and removed pages, end to end, on TestSite's editable pages (the testsite-versions alias,
# whose site only knows /editable pages, so incremental crawls are quick).
#   1. full crawl                      → document, version 1
#   2. edit the page, incremental crawl → version 2; version 1 kept
#   3. incremental crawl, no change     → 304 Not Modified, still 2 versions
#   4. delete the page, incremental     → 410 Gone, page marked removed; document and versions kept
#   5. bring it back, incremental       → removed mark cleared, version 3 for the new text
source "$(dirname "$0")/lib.sh"
trap 'restore_workers 2' EXIT

say "Setup: 2 workers"
ensure_stack
workers 2
key="v$(date +%s)"
url="http://testsite-versions:8080/editable/$key"
page="(select id from pages where site_id = 'testsite-versions' and url = '$url')"
versions() { sql "select count(*) from document_versions v join documents d on d.id = v.document_id where d.page_id = $page"; }
current() { sql "select v.version_number from documents d join document_versions v on v.id = d.current_version_id where d.page_id = $page"; }
current_text() { sql "select b.text from documents d join content_blocks b on b.document_version_id = d.current_version_id where d.page_id = $page and b.ordinal = 1"; }
fetch_status() { sql "select f.status_code from page_fetches f join crawl_tasks t on t.id = f.crawl_task_id where t.crawl_job_id = '$1' and t.url = '$url'"; }
removed() { sql "select (removed_at is not null)::int from pages where id = $page"; }
crawl() { local job; job=$(start_crawl "$url" testsite-versions "$1"); wait_for_job "$job" 120; echo "$job"; }

say "1. Full crawl of /editable/$key"
job=$(crawl Full)
check "fetch" "$(fetch_status "$job")" "200"
check "versions" "$(versions)" "1"
check "current version" "$(current)" "1"
check "current text" "$(current_text)" "Original content."

say "2. Edit the page, then an incremental crawl"
curl -sf -X POST "localhost:8090/editable/$key" --data-binary 'Changed content.' >/dev/null
job=$(crawl Incremental)
check "fetch (ETag changed)" "$(fetch_status "$job")" "200"
check "versions (version 1 kept)" "$(versions)" "2"
check "current version" "$(current)" "2"
check "current text" "$(current_text)" "Changed content."

say "3. Incremental crawl without a change"
job=$(crawl Incremental)
check "fetch (If-None-Match matched)" "$(fetch_status "$job")" "304"
check "versions" "$(versions)" "2"
check "current version" "$(current)" "2"

say "4. Delete the page, then an incremental crawl"
curl -sf -X DELETE "localhost:8090/editable/$key" >/dev/null
job=$(crawl Incremental)
check "fetch" "$(fetch_status "$job")" "410"
check "page marked removed" "$(removed)" "1"
check "document and versions kept" "$(versions)" "2"

say "5. Bring the page back, then an incremental crawl"
curl -sf -X POST "localhost:8090/editable/$key" --data-binary 'Restored content.' >/dev/null
job=$(crawl Incremental)
check "fetch" "$(fetch_status "$job")" "200"
check "page restored (removed mark cleared)" "$(removed)" "0"
check "versions" "$(versions)" "3"
check "current text" "$(current_text)" "Restored content."
finish
