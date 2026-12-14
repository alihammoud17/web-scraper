#!/usr/bin/env bash
# Database dump (P20): writes data/dump/scraper-phase-2.dump (pg_dump custom format, git-ignored; published as a GitHub
# Release, data/dump/README.md) without what may not be published. Read-only on the live database:
#   1. copies it into `scraper_public` (pg_dump | pg_restore, inside the postgres container), without the embeddings'
#      rows (185 MB, rebuilt by `worker --reindex`; they are vectors of text we may not publish);
#   2. runs scripts/dump-db.sql in the copy: no forum or unlicensed text, no raw pages or headers, no password hashes;
#   3. dumps the copy to the file;
#   4. checks the copy and the file, each check printing ok or FAIL, restores the file into `scraper_restore_check`
#      and compares every table's row count;
#   5. drops both scratch databases and prints the file's size and SHA-256.
# Usage: scripts/dump-db.sh        (the stack running with the crawled data; takes about a minute)
# Expected: every check ok, then "RESULT: PASS". The live database's row counts are the same before and after.
source "$(dirname "$0")/lib.sh"

COPY=scraper_public
RESTORE=scraper_restore_check
OUT=data/dump/scraper-phase-2.dump

pg() { docker compose exec -T postgres "$@"; }
# sql_in <database> <query>: one unaligned result, like lib.sh's sql (which reads the live database).
sql_in() { pg psql -U "$PG_USER" -d "$1" -tAc "$2"; }
drop_scratch() { for db in "$COPY" "$RESTORE"; do pg dropdb -U "$PG_USER" --if-exists "$db" >/dev/null 2>&1 || true; done; }
trap drop_scratch EXIT

# Every table's row count, "table=n" sorted by name.
ROW_COUNTS="select string_agg(table_name || '=' || (xpath('/row/c/text()',
  query_to_xml(format('select count(*) as c from %I', table_name), false, true, '')))[1]::text, ' ' order by table_name)
  from information_schema.tables where table_schema = 'public' and table_type = 'BASE TABLE'"
without_embeddings() { tr ' ' '\n' <<< "$1" | grep -v '^embeddings=' | tr '\n' ' '; }

# The documents whose text may be published: the same rule as dump-db.sql, the other way round.
LICENSED="select d.id from documents d join pages p on p.id = d.page_id join document_licences l on l.document_id = d.id
  where p.site_id <> 'jenkins-community' and l.licence is not null"
REDACTED="select d.id from documents d join pages p on p.id = d.page_id join document_licences l on l.document_id = d.id
  where p.site_id = 'jenkins-community' or l.licence is null"
# A hash of every block's text (and list items and table cells) of the licensed documents, and of their chunks' text.
BLOCKS_HASH="select md5(coalesce(string_agg(b.id || ':' || coalesce(b.text, '') || coalesce(array_to_string(b.list_items, chr(10)), '')
  || coalesce(b.header::text, '') || coalesce(b.rows::text, ''), '|' order by b.id), ''))
  from content_blocks b join document_versions v on v.id = b.document_version_id where v.document_id in ($LICENSED)"
CHUNKS_HASH="select md5(coalesce(string_agg(c.id || ':' || c.text || c.embed_text, '|' order by c.id), ''))
  from chunks c where c.document_id in ($LICENSED)"
PER_SITE="select string_agg(site_id || '=' || n, ' ' order by site_id)
  from (select p.site_id, count(*) n from documents d join pages p on p.id = d.page_id group by 1) x"

say "Live database ($PG_DB)"
live_before=$(sql "$ROW_COUNTS")
live_sites=$(sql "$PER_SITE")
live_blocks=$(sql "$BLOCKS_HASH")
live_chunks=$(sql "$CHUNKS_HASH")
info "documents per site: $live_sites"
info "redacted documents (forum, or no licence): $(sql "select count(*) from ($REDACTED) x")"

say "1. Copy into $COPY (embeddings' rows left out)"
drop_scratch
pg createdb -U "$PG_USER" "$COPY"
pg sh -c "pg_dump -U '$PG_USER' -Fc --exclude-table-data=embeddings '$PG_DB' | pg_restore -U '$PG_USER' -d '$COPY' --exit-on-error"
info "copied: $(sql_in "$COPY" "select count(*) from documents") documents"

say "2. Redact the copy (scripts/dump-db.sql)"
pg psql -U "$PG_USER" -d "$COPY" -tA -q -f - < scripts/dump-db.sql | sed 's/^/   /'

say "3. Dump the copy to $OUT"
mkdir -p "$(dirname "$OUT")"
pg pg_dump -U "$PG_USER" -Fc "$COPY" > "$OUT"
info "$(du -h "$OUT" | cut -f1)"

say "4. Checks"
check "redacted documents: block text, list items or tables left" \
  "$(sql_in "$COPY" "select count(*) from content_blocks b join document_versions v on v.id = b.document_version_id
     where v.document_id in ($REDACTED) and (b.text is not null or b.list_items is not null or b.caption is not null
     or b.header is not null or b.rows is not null)")" "0"
check "redacted documents: chunk text or embedding input left" \
  "$(sql_in "$COPY" "select count(*) from chunks where document_id in ($REDACTED) and (text <> '' or embed_text <> '')")" "0"
check "redacted documents: version search vectors left" \
  "$(sql_in "$COPY" "select count(*) from document_versions where document_id in ($REDACTED) and search_vector is not null")" "0"
check "raw pages (page_fetches.raw_html) or headers left" \
  "$(sql_in "$COPY" "select count(*) from page_fetches where raw_html is not null or headers <> '{}'::jsonb")" "0"
check "password hashes left" "$(sql_in "$COPY" "select count(*) from users where password_hash <> ''")" "0"
check "embeddings" "$(sql_in "$COPY" "select count(*) from embeddings")" "0"
check "documents per site, as in the live database" "$(sql_in "$COPY" "$PER_SITE")" "$live_sites"
check "licensed documents: block text unchanged (md5)" "$(sql_in "$COPY" "$BLOCKS_HASH")" "$live_blocks"
check "licensed documents: chunk text unchanged (md5)" "$(sql_in "$COPY" "$CHUNKS_HASH")" "$live_chunks"
check "every other table's row count, as in the live database" \
  "$(without_embeddings "$(sql_in "$COPY" "$ROW_COUNTS")")" "$(without_embeddings "$live_before")"
check "model_calls kept (the cost ledger)" "$(sql_in "$COPY" "select count(*) from model_calls")" "$(sql "select count(*) from model_calls")"

pg createdb -U "$PG_USER" "$RESTORE"
pg pg_restore -U "$PG_USER" -d "$RESTORE" --exit-on-error < "$OUT"
check "the file restores into $RESTORE with the same row counts" "$(sql_in "$RESTORE" "$ROW_COUNTS")" "$(sql_in "$COPY" "$ROW_COUNTS")"
check "live database: row counts unchanged (no crawl running)" "$(sql "$ROW_COUNTS")" "$live_before"

say "5. Drop $COPY and $RESTORE"
drop_scratch
check "scratch databases left" \
  "$(sql "select count(*) from pg_database where datname in ('$COPY', '$RESTORE')")" "0"
sha=$( (command -v sha256sum >/dev/null && sha256sum "$OUT" || shasum -a 256 "$OUT") | cut -d' ' -f1)
info "file:    $OUT"
info "size:    $(wc -c < "$OUT" | tr -d ' ') bytes ($(du -h "$OUT" | cut -f1))"
info "SHA-256: $sha"
info "rows:    $(without_embeddings "$live_before")embeddings=0"
finish
