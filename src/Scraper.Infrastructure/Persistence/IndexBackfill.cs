using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scraper.Application.Ai;

namespace Scraper.Infrastructure.Persistence;

/// <summary>
/// The worker's <c>--reindex</c> command (P16b): chunks the current versions that have no chunks (<see cref="ChunkBackfill"/>),
/// then enqueues one index job for every current version with a chunk that has no embedding for the configured model.
/// Idempotent: once the jobs have run, a second run chunks nothing and enqueues nothing.
/// </summary>
public sealed class IndexBackfill(ScraperDbContext db, ChunkBackfill chunks, IIndexQueue queue, EmbeddingModel model, ILogger<IndexBackfill> logger)
{
    private const int BatchSize = 500;

    /// <summary>Returns how many index jobs it enqueued.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await chunks.RunAsync(cancellationToken);

        var enqueued = 0;
        var after = Guid.Empty;
        while (true)
        {
            var batch = await db.Database.SqlQuery<Guid>($"""
                SELECT d.current_version_id AS "Value"
                FROM documents d
                WHERE d.current_version_id > {after}
                  AND EXISTS (SELECT 1 FROM chunks c
                              WHERE c.document_version_id = d.current_version_id
                                AND NOT EXISTS (SELECT 1 FROM embeddings e WHERE e.model = {model.Name} AND e.content_hash = c.content_hash))
                ORDER BY d.current_version_id
                LIMIT {BatchSize}
                """).ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }
            await queue.PublishAsync([.. batch.Select(id => new IndexJobMessage(id, Attempt: 1))], cancellationToken);
            enqueued += batch.Count;
            after = batch[^1];
        }
        logger.LogInformation("Reindex: {Count} index jobs enqueued for model {Model}", enqueued, model.Name);
        return enqueued;
    }
}
