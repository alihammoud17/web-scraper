using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Domain.Content;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>Documents for <c>GET /documents</c>, <c>GET /documents/{id}</c> and <c>GET /documents/{id}/versions</c>.</summary>
public sealed class DocumentQueries(ScraperDbContext db)
{
    public const string Active = "active";
    public const string Removed = "removed";

    private const string VersionForeignKey = "DocumentVersionId";

    /// <param name="status">"active", "removed" or null for both.</param>
    /// <param name="from">Inclusive lower bound on the current version's capture time.</param>
    /// <param name="to">Exclusive upper bound on the current version's capture time.</param>
    public async Task<PagedResponse<DocumentSummary>> ListAsync(
        string? siteId, string? status, DateTimeOffset? from, DateTimeOffset? to, PageRequest page, CancellationToken cancellationToken)
    {
        var rows = Current();
        if (siteId is not null)
        {
            rows = rows.Where(r => r.Page.SiteId == siteId);
        }
        if (status == Active)
        {
            rows = rows.Where(r => r.Page.RemovedAt == null);
        }
        else if (status == Removed)
        {
            rows = rows.Where(r => r.Page.RemovedAt != null);
        }
        if (from is { } lower)
        {
            rows = rows.Where(r => r.Version.CapturedAt >= lower);
        }
        if (to is { } upper)
        {
            rows = rows.Where(r => r.Version.CapturedAt < upper);
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(r => r.Version.CapturedAt).ThenByDescending(r => r.Document.Id)
            .Skip(page.Offset).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return new PagedResponse<DocumentSummary>([.. items.Select(Summary)], page.Page, page.PageSize, total);
    }

    public async Task<DocumentResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await Current().SingleOrDefaultAsync(r => r.Document.Id == id, cancellationToken);
        if (row is null)
        {
            return null;
        }
        var versionId = row.Version.Id;
        var blocks = await db.ContentBlocks.AsNoTracking()
            .Where(b => EF.Property<Guid>(b, VersionForeignKey) == versionId)
            .OrderBy(b => b.Ordinal)
            .ToListAsync(cancellationToken);
        // The stored jsonb as is: the typed *Fields record already chose its shape when it was written (ADR 0010).
        var siteFields = (await db.Database.SqlQuery<string>(
            $"SELECT site_fields::text AS \"Value\" FROM document_versions WHERE id = {versionId}").ToListAsync(cancellationToken)).Single();
        var metrics = await db.MetricsSnapshots.AsNoTracking()
            .Where(m => m.DocumentId == id)
            .OrderByDescending(m => m.CapturedAt).ThenByDescending(m => m.Id)
            .Select(m => new MetricsDto(m.CapturedAt, m.Likes, m.Views, m.Replies, m.Stars))
            .FirstOrDefaultAsync(cancellationToken);

        using var fields = JsonDocument.Parse(siteFields);
        var (document, page, version) = (row.Document, row.Page, row.Version);
        return new DocumentResponse(
            document.Id, page.Id, page.SiteId, page.Url.Value, document.Kind.ToString(), StatusOf(page.RemovedAt), document.FirstSeenAt,
            page.RemovedAt, version.Id, version.VersionNumber, version.Title, version.PublishedAt, version.CapturedAt,
            version.ContentHash.Value, version.Concepts, fields.RootElement.Clone(), [.. blocks.Select(ToDto)], metrics);
    }

    /// <summary>Null when the document doesn't exist.</summary>
    public async Task<IReadOnlyList<DocumentVersionSummary>?> VersionsAsync(Guid id, CancellationToken cancellationToken)
    {
        var current = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(d => new { d.CurrentVersionId }).SingleOrDefaultAsync(cancellationToken);
        if (current is null)
        {
            return null;
        }
        var versions = await db.DocumentVersions.AsNoTracking()
            .Where(v => v.DocumentId == id)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new
            {
                v.Id,
                v.VersionNumber,
                v.ContentHash,
                v.CapturedAt,
                v.Title,
                Blocks = db.ContentBlocks.Count(b => EF.Property<Guid>(b, VersionForeignKey) == v.Id),
            })
            .ToListAsync(cancellationToken);
        return [.. versions.Select(v => new DocumentVersionSummary(
            v.Id, v.VersionNumber, v.ContentHash.Value, v.CapturedAt, v.Title, v.Blocks, v.Id == current.CurrentVersionId))];
    }

    /// <summary>One version with its blocks; null when the document or that version doesn't exist.</summary>
    public async Task<DocumentVersionResponse?> VersionAsync(Guid id, int number, CancellationToken cancellationToken)
    {
        var current = await db.Documents.AsNoTracking().Where(d => d.Id == id).Select(d => new { d.CurrentVersionId }).SingleOrDefaultAsync(cancellationToken);
        if (current is null)
        {
            return null;
        }
        var version = await db.DocumentVersions.AsNoTracking()
            .SingleOrDefaultAsync(v => v.DocumentId == id && v.VersionNumber == number, cancellationToken);
        if (version is null)
        {
            return null;
        }
        var versionId = version.Id;
        var blocks = await db.ContentBlocks.AsNoTracking()
            .Where(b => EF.Property<Guid>(b, VersionForeignKey) == versionId)
            .OrderBy(b => b.Ordinal)
            .ToListAsync(cancellationToken);
        return new DocumentVersionResponse(
            version.Id, id, version.VersionNumber, version.ContentHash.Value, version.CapturedAt, version.Title,
            version.Id == current.CurrentVersionId, [.. blocks.Select(ToDto)]);
    }

    /// <summary>The document's metrics snapshots, newest first (at most <paramref name="limit"/>); null when it doesn't exist.</summary>
    public async Task<IReadOnlyList<MetricsDto>?> MetricsAsync(Guid id, int limit, CancellationToken cancellationToken)
    {
        if (!await db.Documents.AsNoTracking().AnyAsync(d => d.Id == id, cancellationToken))
        {
            return null;
        }
        return await db.MetricsSnapshots.AsNoTracking()
            .Where(m => m.DocumentId == id)
            .OrderByDescending(m => m.CapturedAt).ThenByDescending(m => m.Id)
            .Take(limit)
            .Select(m => new MetricsDto(m.CapturedAt, m.Likes, m.Views, m.Replies, m.Stars))
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Row> Current() =>
        from document in db.Documents.AsNoTracking()
        join page in db.Pages.AsNoTracking() on document.PageId equals page.Id
        join version in db.DocumentVersions.AsNoTracking() on document.CurrentVersionId equals (Guid?)version.Id
        select new Row { Document = document, Page = page, Version = version };

    private static DocumentSummary Summary(Row row) => new(
        row.Document.Id, row.Page.SiteId, row.Page.Url.Value, row.Document.Kind.ToString(), row.Version.Title, StatusOf(row.Page.RemovedAt),
        row.Version.VersionNumber, row.Version.CapturedAt, row.Document.FirstSeenAt, row.Page.RemovedAt);

    private static string StatusOf(DateTimeOffset? removedAt) => removedAt is null ? Active : Removed;

    private static BlockDto ToDto(Block block) => block switch
    {
        TableBlock table => new BlockDto(table.Ordinal, "table", null, null, null, null, null, table.Caption, table.Header, table.Rows),
        ContentBlock content => new BlockDto(
            content.Ordinal, content.Kind.ToString().ToLowerInvariant(), content.Text, content.HeadingLevel, content.ListItems,
            content.ListOrdered, content.CodeLanguage, null, null, null),
        _ => throw new InvalidOperationException($"Unknown block type {block.GetType().Name}."),
    };

    // An object initializer, not a constructor: EF can translate filters and ordering on its members.
    private sealed class Row
    {
        public required Document Document { get; init; }

        public required Domain.Pages.Page Page { get; init; }

        public required DocumentVersion Version { get; init; }
    }
}
