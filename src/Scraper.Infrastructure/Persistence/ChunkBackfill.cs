using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scraper.Application.Content.Chunking;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Persistence;

/// <summary>
/// Chunks every current version that has none (P16a). New versions are chunked when they are written, but the versions
/// stored before P16a never will be: an unchanged re-crawl creates no version. Run by the migrator after the migrations;
/// idempotent (ON CONFLICT), so a second run finds nothing to do. Each version is chunked in its own transaction.
/// </summary>
public sealed class ChunkBackfill(ScraperDbContext db, ILogger<ChunkBackfill> logger)
{
    private const int BatchSize = 100;

    /// <summary>Returns how many versions it chunked.</summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var done = 0;
        var after = Guid.Empty;
        while (true)
        {
            // Keyset paging: a version that gives no chunks is not picked up again.
            var batch = await db.Database.SqlQuery<VersionRow>($"""
                SELECT v.id AS version_id, p.site_id AS site_id, p.url AS url
                FROM documents d
                JOIN document_versions v ON v.id = d.current_version_id
                JOIN pages p ON p.id = d.page_id
                WHERE v.id > {after} AND NOT EXISTS (SELECT 1 FROM chunks c WHERE c.document_version_id = v.id)
                ORDER BY v.id
                LIMIT {BatchSize}
                """).ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }
            foreach (var row in batch)
            {
                var version = await db.DocumentVersions.AsNoTracking().Include(v => v.Blocks).SingleAsync(v => v.Id == row.VersionId, cancellationToken);
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                await ChunkWriter.InsertAsync(db, DocumentChunks.Create(version, row.SiteId, NormalizedUrl.Create(row.Url)), cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                done++;
            }
            after = batch[^1].VersionId;
        }
        logger.LogInformation("Chunk backfill: {Count} current versions chunked", done);
        return done;
    }

    private sealed record VersionRow(Guid VersionId, string SiteId, string Url);
}
