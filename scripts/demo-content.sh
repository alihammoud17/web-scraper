#!/usr/bin/env bash
# Live demo (not run in CI): crawl GTA BOOM (database pages 1-4 → 144 vehicle pages) and GTA5-Mods listing pages 1-2
# (→ about 40 mod pages) politely, at 0.5 req/s each, in parallel (each site has its own rate limit): about 6 minutes.
# Expected: at least 100 valid GTA BOOM vehicle documents, GTA5-Mods mod documents with metrics snapshots, no image
# URLs or download links in any block, and few or no rejections (their reasons are printed).
source "$(dirname "$0")/lib.sh"
trap 'restore_workers 2' EXIT

say "Setup: 2 workers"
ensure_stack
workers 2

start() {
  curl -sf -X POST localhost:8080/crawls -H 'content-type: application/json' -d "$1" \
    | python3 -c 'import sys,json; print(json.load(sys.stdin)["jobId"])'
}
say "Start both crawls (live sites, 0.5 req/s each)"
boom=$(start '{"siteId":"gtaboom"}')
mods=$(start '{"siteId":"gta5mods","seeds":["https://www.gta5-mods.com/vehicles","https://www.gta5-mods.com/vehicles/2"]}')
info "gtaboom job $boom, gta5mods job $mods"
wait_for_job "$boom" 1500
wait_for_job "$mods" 1500

docs() { sql "select count(distinct d.id) from crawl_tasks t join documents d on d.page_id = t.page_id where t.crawl_job_id = '$1'"; }
rejections() { sql "select count(*) from document_rejections r join crawl_tasks t on t.id = r.crawl_task_id where t.crawl_job_id = '$1'"; }
blocks_matching() {
  sql "select count(*) from crawl_tasks t join documents d on d.page_id = t.page_id join content_blocks b on b.document_version_id = d.current_version_id
       where t.crawl_job_id in ('$boom', '$mods') and (b.text ilike '$1' or b.rows::text ilike '$1')"
}

say "Results"
n_boom=$(docs "$boom"); n_mods=$(docs "$mods")
info "gtaboom: $(sql "select count(*) from crawl_tasks where crawl_job_id = '$boom'") pages crawled, $n_boom documents, $(rejections "$boom") rejections"
info "gta5mods: $(sql "select count(*) from crawl_tasks where crawl_job_id = '$mods'") pages crawled, $n_mods documents, $(rejections "$mods") rejections"
check "gtaboom vehicle documents ≥ 100" "$([ "$n_boom" -ge 100 ] && echo yes || echo "no ($n_boom)")" "yes"
check "gta5mods mod documents ≥ 20" "$([ "$n_mods" -ge 20 ] && echo yes || echo "no ($n_mods)")" "yes"
check "gta5mods metrics snapshots (one per mod document)" \
  "$(sql "select count(*) from metrics_snapshots m join crawl_tasks t on t.id = m.crawl_task_id where t.crawl_job_id = '$mods'")" "$n_mods"
check "blocks with an image URL" "$(blocks_matching '%.jpg%')" "0"
check "blocks with a download link" "$(blocks_matching '%/download/%')" "0"
info "rejection reasons (selector breakage shows up here):"
sql "select '     ' || r.reason || ': ' || count(*) from document_rejections, unnest(reasons) r(reason)
     where crawl_task_id in (select id from crawl_tasks where crawl_job_id in ('$boom', '$mods')) group by r.reason order by count(*) desc"
info "the Adder:"
sql "select '     ' || v.title || ' | ' || (v.site_fields->>'vehicleClass') || ' | $' || (v.site_fields->>'priceGtaDollars') || ' | ' ||
            (select count(*) from content_blocks b where b.document_version_id = v.id) || ' blocks'
     from document_versions v where v.vehicle_name = 'Truffade Adder'"
finish
