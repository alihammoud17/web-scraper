# Sourced, hidden, by tapes/p2-changed.tape: a test page whose fact the video changes (TestSite's /editable, the
# testsite-versions site). Needs term.sh first ($T, psql_, ask).
key=video-$(date +%s); url="http://testsite-versions:8080/editable/$key"
q="After how many minutes is an idle agent disconnected on the demo controller?"
# plant <minutes>: writes the page with that fact.
plant() {
  printf '<h1>Idle agents on the demo controller</h1>\n<p>On the demo controller, an idle Jenkins agent is disconnected after %s minutes. The timeout is set in Manage Jenkins, Nodes.</p>\n' "$1" \
    | curl -s -o /dev/null -X POST "localhost:8090/editable/$key" -H 'content-type: text/html' --data-binary @-
}
# crawl Full|Incremental: crawls only that page.
crawl() {
  curl -s -o /dev/null -X POST localhost:8080/crawls -H "Authorization: Bearer $T" -H 'content-type: application/json' \
    -d "{\"siteId\":\"testsite-versions\",\"mode\":\"$1\",\"seeds\":[\"$url\"]}"
}
# indexed <n>: waits until version n is current and all its chunks have a vector, then says so.
indexed() {
  local sql="select v.version_number, count(c.id), count(e.content_hash) from documents d join pages p on p.id = d.page_id
    join document_versions v on v.id = d.current_version_id left join chunks c on c.document_version_id = v.id
    left join embeddings e on e.content_hash = c.content_hash where p.url = '$url' group by 1"
  until psql_ -tAc "$sql" | awk -F'|' -v n="$1" '$1 == n && $2 > 0 && $2 == $3 { ok = 1 } END { exit !ok }'; do sleep 2; done
  echo "version $1 is current, and its chunks are embedded"
}
# forget: removes the page afterwards (it sits close to the evaluation's question S6).
forget() { curl -s -o /dev/null -X DELETE "localhost:8090/editable/$key"; crawl Incremental; }
