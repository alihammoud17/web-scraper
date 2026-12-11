using Microsoft.EntityFrameworkCore;
using Scraper.Application.Search;
using Scraper.Contracts;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>
/// Full-text search over the current version of every document whose page isn't removed (ADR 0016):
/// <c>websearch_to_tsquery</c> (quotes, <c>or</c>, <c>-word</c>), the GIN-indexed <c>search_vector</c>, <c>ts_rank</c>
/// with length normalization, and <c>ts_headline</c> snippets computed only for the requested page. No <c>LIKE</c>.
/// </summary>
public sealed class SearchQueries(ScraperDbContext db)
{
    public async Task<PagedResponse<SearchHit>> SearchAsync(string text, string? siteId, PageRequest page, CancellationToken cancellationToken)
    {
        // '' stands for "every site": a null parameter has no type for PostgreSQL to compare with.
        var site = siteId ?? string.Empty;
        var total = (await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value"
            FROM documents d
            JOIN document_versions v ON v.id = d.current_version_id
            JOIN pages p ON p.id = d.page_id
            WHERE v.search_vector @@ websearch_to_tsquery('english', {text})
              AND p.removed_at IS NULL AND ({site} = '' OR p.site_id = {site})
            """).ToListAsync(cancellationToken)).Single();

        // Rank and page first; ts_headline (which re-parses the document's text) runs only on the rows of this page.
        var rows = await db.Database.SqlQuery<SearchRow>($"""
            WITH query AS (SELECT websearch_to_tsquery('english', {text}) AS q),
            hits AS (
                SELECT d.id AS document_id, p.site_id, p.url, d.kind, v.id AS version_id, v.title, v.captured_at,
                       ts_rank(v.search_vector, query.q, 1) AS rank
                FROM query, documents d
                JOIN document_versions v ON v.id = d.current_version_id
                JOIN pages p ON p.id = d.page_id
                WHERE v.search_vector @@ query.q
                  AND p.removed_at IS NULL AND ({site} = '' OR p.site_id = {site})
                ORDER BY rank DESC, d.id
                LIMIT {page.PageSize} OFFSET {page.Offset}
            )
            SELECT h.document_id, h.site_id, h.url, h.kind, h.title, h.captured_at, h.rank::float8 AS rank,
                   ts_headline('english',
                               concat_ws(E'\n', h.title, document_heading_text(h.version_id), document_body_text(h.version_id, false)),
                               query.q, {Snippets.HeadlineOptions}) AS snippet
            FROM hits h, query
            ORDER BY h.rank DESC, h.document_id
            """).ToListAsync(cancellationToken);

        return new PagedResponse<SearchHit>(
            [.. rows.Select(r => new SearchHit(r.DocumentId, r.SiteId, r.Url, r.Title, r.Kind, r.Rank, Snippets.ToHtml(r.Snippet), r.CapturedAt))],
            page.Page, page.PageSize, total);
    }

    private sealed record SearchRow(
        Guid DocumentId, string SiteId, string Url, string Kind, string Title, DateTimeOffset CapturedAt, double Rank, string Snippet);
}
