using Microsoft.EntityFrameworkCore;
using Scraper.Application.Ai;
using Scraper.Application.Search;
using Scraper.Domain.Content;

namespace Scraper.Infrastructure.Persistence;

/// <summary>
/// Hybrid retrieval over the chunks of current versions (<c>current_chunks</c>: pages not removed), P17; moved here from
/// the API in P18a so a worker answering <c>/ask</c> runs the same SQL. One statement ranks the chunks twice and returns
/// the union of both tops, at most 40 candidates, each with its positions, scores, text, snippet and licence:
/// <list type="bullet">
/// <item><b>Keyword</b>: the chunk's <c>search_vector</c> (GIN) against the question's stems ORed together (AND would find
/// nothing for most questions), ranked by <c>ts_rank</c> with length normalization, as <c>/search</c> (ADR 0016).</item>
/// <item><b>Vector</b>: cosine distance to the cached embedding of the chunk's text for the model that embedded the
/// question. An exact scan, on purpose: the HNSW index covers every cached vector, so filtering it afterwards by site and
/// current version could return fewer than the top asked for, and the scan covers a few thousand chunks.</item>
/// </list>
/// One chunker's chunks at a time: the sentence-window chunks repeat the structure chunks' text (P19's evaluation compares
/// the two). The licence comes from the <c>document_licences</c> view (P18a).
/// </summary>
public sealed class PostgresChunkRetriever(ScraperDbContext db) : IChunkRetriever
{
    public async Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(
        string text, QueryEmbedding? embedding, string? siteId, ChunkerKind chunker, CancellationToken cancellationToken)
    {
        // '' stands for "every site" (a null parameter has no type). Without a vector the model is '': the vector ranking
        // and the distances then join no embedding, and the placeholder vector is never compared.
        var site = siteId ?? string.Empty;
        var model = embedding?.Model ?? string.Empty;
        var vector = embedding?.Vector ?? [0f];
        var chunkerName = chunker.ToString();

        var rows = await db.Database.SqlQuery<CandidateRow>($"""
            WITH query AS (
                SELECT to_tsquery('english', replace(plainto_tsquery('english', {text})::text, '&', '|')) AS q
            ),
            keyword AS (
                SELECT c.id, row_number() OVER (ORDER BY ts_rank(c.search_vector, query.q, 1) DESC, c.id)::int AS position
                FROM current_chunks c, query
                WHERE c.search_vector @@ query.q AND c.chunker = {chunkerName} AND ({site} = '' OR c.site_id = {site})
                ORDER BY position
                LIMIT {IChunkRetriever.PerList}
            ),
            nearest AS (
                SELECT c.id, row_number() OVER (ORDER BY e.embedding <=> {vector}::vector, c.id)::int AS position
                FROM current_chunks c
                JOIN embeddings e ON e.model = {model} AND e.content_hash = c.content_hash
                WHERE c.chunker = {chunkerName} AND ({site} = '' OR c.site_id = {site})
                ORDER BY position
                LIMIT {IChunkRetriever.PerList}
            )
            SELECT c.id AS chunk_id, c.document_id, c.site_id, c.source_url AS url, v.title, c.heading_path, c.text,
                   ts_headline('english', c.text, query.q, {Snippets.HeadlineOptions}) AS snippet,
                   l.licence,
                   keyword.position AS keyword_position, nearest.position AS vector_position,
                   CASE WHEN c.search_vector @@ query.q THEN ts_rank(c.search_vector, query.q, 1)::float8 END AS keyword_rank,
                   (e.embedding <=> {vector}::vector)::float8 AS vector_distance
            FROM (SELECT id FROM keyword UNION SELECT id FROM nearest) candidate
            JOIN chunks c ON c.id = candidate.id
            JOIN document_versions v ON v.id = c.document_version_id
            JOIN document_licences l ON l.document_id = c.document_id
            LEFT JOIN keyword ON keyword.id = c.id
            LEFT JOIN nearest ON nearest.id = c.id
            LEFT JOIN embeddings e ON e.model = {model} AND e.content_hash = c.content_hash
            CROSS JOIN query
            """).ToListAsync(cancellationToken);

        return [.. rows.Select(r => new RetrievedChunk(
            r.ChunkId, r.DocumentId, r.SiteId, r.Url, r.Title, r.HeadingPath, r.Text, r.Snippet, r.Licence,
            r.KeywordPosition, r.VectorPosition, r.KeywordRank, r.VectorDistance))];
    }

    private sealed record CandidateRow(
        Guid ChunkId, Guid DocumentId, string SiteId, string Url, string Title, string[] HeadingPath, string Text, string Snippet,
        string? Licence, int? KeywordPosition, int? VectorPosition, double? KeywordRank, double? VectorDistance);
}
