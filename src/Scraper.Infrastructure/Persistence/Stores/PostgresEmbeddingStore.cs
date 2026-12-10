using Microsoft.EntityFrameworkCore;
using Scraper.Application.Ai;

namespace Scraper.Infrastructure.Persistence.Stores;

/// <summary>
/// <see cref="IEmbeddingStore"/> on PostgreSQL. The <c>embeddings</c> table (pgvector, ADR 0021) is outside the EF model:
/// vectors go in as a <c>real[]</c> parameter cast to <c>vector</c>, so no pgvector client package is needed. Writes are
/// <c>INSERT … ON CONFLICT (model, content_hash) DO NOTHING</c> (ADR 0010).
/// </summary>
public sealed class PostgresEmbeddingStore(ScraperDbContext db) : IEmbeddingStore
{
    public async Task<PendingChunks> GetPendingAsync(Guid documentVersionId, string model, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQuery<HashRow>($"""
            SELECT c.content_hash AS content_hash, min(c.embed_text) AS embed_text, count(*)::int AS chunks,
                   bool_or(e.content_hash IS NOT NULL) AS cached
            FROM chunks c
            LEFT JOIN embeddings e ON e.model = {model} AND e.content_hash = c.content_hash
            WHERE c.document_version_id = {documentVersionId}
            GROUP BY c.content_hash
            ORDER BY min(c.ordinal), c.content_hash
            """).ToListAsync(cancellationToken);
        return new PendingChunks(
            [.. rows.Where(r => !r.Cached).Select(r => new PendingChunk(r.ContentHash, r.EmbedText))],
            rows.Where(r => r.Cached).Sum(r => r.Chunks));
    }

    public async Task SaveAsync(string model, IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(embeddings);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var embedding in embeddings)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO embeddings (model, content_hash, embedding, created_at)
                VALUES ({model}, {embedding.ContentHash}, {embedding.Vector.ToArray()}::vector, now())
                ON CONFLICT (model, content_hash) DO NOTHING
                """, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private sealed record HashRow(string ContentHash, string EmbedText, int Chunks, bool Cached);
}
