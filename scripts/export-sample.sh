#!/usr/bin/env bash
# Sample-data export (P12): writes data/sample/<site>.json for jenkins-io, artifacthub, jenkins-community and
# testsite-versions from the database (read-only; scripts/export-sample.sql), then checks the files.
# Usage:
#   scripts/export-sample.sh            export and check
#   scripts/export-sample.sh <site>…    export only these sites (e.g. jenkins-community), then check all four files
#   scripts/export-sample.sh licences   only count Artifact Hub packages by licence: their own, their source
#                                       repository's (docs/compliance/artifacthub-repository-licences.csv), or
#                                       neither (run right after the live crawl: only licensed packages count toward 100)
# Needs the stack running with crawled data: scripts/demo-live-sites.sh, scripts/demo-versioning.sh and, at least 12 h
# later, an incremental forum re-crawl (README "Reproducing the results").
# Expected: valid JSON; at least 100 documents per live site: full ones for jenkins-io and Artifact Hub (packages with
# a licence), metadata and links only for the forum (no licence stated, P13); every document has versions (with blocks
# unless it's metadata only), links, metrics, site fields and an attribution; a notice per file; at least one document
# with two or more versions.
source "$(dirname "$0")/lib.sh"

# The hand-checked licences of Artifact Hub packages' source repositories, as SQL that loads the temporary table
# repo_licences (used when a package states no licence itself).
repo_licences_sql() {
  python3 - docs/compliance/artifacthub-repository-licences.csv <<'EOF'
import csv, sys
quote = lambda v: "'" + v.replace("'", "''") + "'"
rows = list(csv.DictReader(open(sys.argv[1], newline="")))
columns = ["artifacthub_repository", "package", "source_repository", "license", "license_file", "checked"]
print("create temp table repo_licences (" + ", ".join(f"{c} text" for c in columns) + ");")
print("insert into repo_licences values " + ",\n  ".join("(" + ", ".join(quote(r[c]) for c in columns) + ")" for r in rows) + ";")
EOF
}

licences() {
  { repo_licences_sql; echo "
    select count(*) filter (where pkg is not null) || ' with their own licence, ' ||
           count(*) filter (where pkg is null and repo) || ' with their source repository''s licence, ' ||
           count(*) filter (where pkg is null and not repo) || ' with neither (metadata only)'
    from (select nullif(v.site_fields ->> 'license', '') as pkg,
                 exists (select 1 from repo_licences r where r.artifacthub_repository = v.site_fields ->> 'repository'
                         and r.package in ('*', split_part(p.url, '/', 7))) as repo
          from documents d join pages p on p.id = d.page_id join document_versions v on v.id = d.current_version_id
          where p.site_id = 'artifacthub') x;"; } \
    | docker compose exec -T postgres psql -U "$PG_USER" -d "$PG_DB" -tA -q -f -
}

if [ "${1:-}" = licences ]; then
  say "Artifact Hub packages"
  info "$(licences)"
  exit 0
fi

out=data/sample
mkdir -p "$out"
exported_at=$(date -u +%Y-%m-%dT%H:%M:%SZ)
say "Export ($exported_at)"
sites=(jenkins-io artifacthub jenkins-community testsite-versions)
[ $# -gt 0 ] && sites=("$@")
for site in "${sites[@]}"; do
  { repo_licences_sql; cat scripts/export-sample.sql; } \
    | docker compose exec -T postgres psql -U "$PG_USER" -d "$PG_DB" -v site="$site" -v exported_at="$exported_at" -tA -q -f - \
    | python3 -c 'import json, sys; json.dump(json.load(sys.stdin), sys.stdout, indent=2, ensure_ascii=False); print()' > "$out/$site.json"
  info "$out/$site.json  $(du -h "$out/$site.json" | cut -f1)"
done
info "Artifact Hub: $(licences)"

say "Checks"
results=$(python3 - "$out" <<'EOF'
import json, sys
from pathlib import Path

folder = Path(sys.argv[1])
live = {"jenkins-io", "artifacthub", "jenkins-community"}
metadata_only = {"jenkins-community"}  # no content licence stated (docs/compliance/sites.md): documents, not full ones
problems, multi = [], []
for site in ["jenkins-io", "artifacthub", "jenkins-community", "testsite-versions"]:
    data = json.loads((folder / f"{site}.json").read_text())
    docs = data["documents"]
    if not data.get("notice"):
        problems.append(f"{site}: no notice")
    full = 0
    for d in docs:
        for key in ("url", "attribution", "siteFields", "links", "versions", "metrics"):
            if key not in d:
                problems.append(f"{site}: {d.get('url')} has no {key}")
        included = d["attribution"].get("contentIncluded", True)
        if included and not all(v["blocks"] for v in d["versions"]):
            problems.append(f"{site}: {d['url']} has a version without blocks")
        if "license" not in d["attribution"] and site in live:
            problems.append(f"{site}: {d['url']} has no licence in its attribution")
        if site in metadata_only and (included or any(v["blocks"] for v in d["versions"])):
            problems.append(f"{site}: {d['url']} includes content")
        full += (included or site in metadata_only) and bool(d["versions"])
        if len(d["versions"]) >= 2:
            multi.append(f"{site} {d['url']} ({len(d['versions'])} versions)")
    print(f"documents:{site}:{full}")
for line in multi:
    print(f"multi:{line}")
print(f"multicount:{len(multi)}")
for p in problems[:20]:
    print(f"problem:{p}")
print(f"problems:{len(problems)}")
EOF
)
for site in jenkins-io artifacthub jenkins-community; do
  n=$(grep "^documents:$site:" <<< "$results" | cut -d: -f3)
  label="full documents"; [ "$site" = jenkins-community ] && label="documents (metadata and links only)"
  check "$label, $site (at least 100)" "$([ "$n" -ge 100 ] && echo "ok ($n)" || echo "too few ($n)")" "ok ($n)"
done
info "testsite-versions: $(grep '^documents:testsite-versions:' <<< "$results" | cut -d: -f3) document(s)"
grep '^problem:' <<< "$results" | cut -d: -f2- | sed 's/^/   /' || true
check "documents missing a field, blocks or licence" "$(grep '^problems:' <<< "$results" | cut -d: -f2)" "0"
multi=$(grep '^multicount:' <<< "$results" | cut -d: -f2)
check "documents with two or more versions (at least 1)" "$([ "$multi" -ge 1 ] && echo "ok ($multi)" || echo "none")" "ok ($multi)"
grep '^multi:' <<< "$results" | cut -d: -f2- | head -20 | sed 's/^/   /' || true
finish
