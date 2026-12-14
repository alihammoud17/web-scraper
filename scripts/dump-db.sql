-- Database dump (P20): removes what may not be published from the COPY `scraper_public`. It never runs on the live
-- database: scripts/dump-db.sh copies the database first, runs this file in the copy, and checks the result.
-- The rule is the P12 export's (scripts/export-sample.sql), read from the existing view `document_licences` (also used
-- by /ask), so there is no second licence list:
--   * forum documents (no licence stated, docs/compliance/sites.md) and documents without a licence (9 Artifact Hub
--     packages): no text. Their blocks' text, list items and tables, their chunks' text and embedding input (the
--     chunk tsvector is generated from it, so it empties too) and their versions' search vectors are cleared.
--     Kept, as in the export: titles, URLs, links, metrics, site fields (with the topic author's handle), versions
--     (hashes and dates) and the chunks' metadata (heading path, token count, hash, author handles).
--   * every site: no raw pages (`page_fetches.raw_html`) and no response headers (they may hold cookies).
--   * users: no password hashes. The migrator seeds both users again after a restore (UserSeeder upserts the hash).
-- Kept everywhere: `model_calls` (the cost ledger; it holds no text). `embeddings` are left out by dump-db.sh's
-- pg_dump (--exclude-table-data); `worker --reindex` rebuilds them.
\set ON_ERROR_STOP on

begin;

create temp table redacted on commit drop as
select l.document_id
from document_licences l
join documents d on d.id = l.document_id
join pages p on p.id = d.page_id
where p.site_id = 'jenkins-community' or l.licence is null;

update content_blocks b
set text = null, list_items = null, caption = null, header = null, rows = null
from document_versions v
where v.id = b.document_version_id and v.document_id in (select document_id from redacted);

update chunks set text = '', embed_text = '' where document_id in (select document_id from redacted);

update document_versions set search_vector = null where document_id in (select document_id from redacted);

update page_fetches set raw_html = null, headers = '{}'::jsonb;

update users set password_hash = '';

select 'redacted documents: ' || count(*) from redacted;

commit;
