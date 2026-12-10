using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using Scraper.Domain.Content;

namespace Scraper.Infrastructure.Persistence;

/// <summary>The one chunk insert, shared by the store (a new version) and the backfill: ON CONFLICT on the natural key (ADR 0010).</summary>
internal static class ChunkWriter
{
    public static async Task InsertAsync(ScraperDbContext db, IReadOnlyList<Chunk> chunks, CancellationToken cancellationToken)
    {
        foreach (var chunk in chunks)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO chunks (id, document_id, document_version_id, site_id, source_url, chunker, ordinal, heading_path, text,
                                    embed_text, token_count, content_hash, author_handles)
                VALUES ({chunk.Id}, {chunk.DocumentId}, {chunk.DocumentVersionId}, {chunk.SiteId}, {chunk.SourceUrl.Value},
                        {chunk.Chunker.ToString()}, {chunk.Ordinal}, {TextArray(chunk.HeadingPath)}, {chunk.Text}, {chunk.EmbedText},
                        {chunk.TokenCount}, {chunk.ContentHash.Value}, {TextArray(chunk.AuthorHandles)})
                ON CONFLICT (document_version_id, chunker, ordinal) DO NOTHING
                """, cancellationToken);
        }
    }

    private static NpgsqlParameter TextArray(IReadOnlyList<string> items) =>
        new() { NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text, Value = items.ToArray() };
}
