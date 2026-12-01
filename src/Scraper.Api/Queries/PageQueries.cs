using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>The latest fetch of a page, for <c>GET /pages/{id}/raw</c>.</summary>
public sealed class PageQueries(ScraperDbContext db)
{
    public abstract record RawResult
    {
        private RawResult()
        {
        }

        public sealed record Found(PageRawResponse Page) : RawResult;

        public sealed record NoPage : RawResult;

        public sealed record NeverFetched : RawResult;
    }

    public async Task<RawResult> GetRawAsync(Guid pageId, CancellationToken cancellationToken)
    {
        var page = await db.Pages.AsNoTracking().SingleOrDefaultAsync(p => p.Id == pageId, cancellationToken);
        if (page is null)
        {
            return new RawResult.NoPage();
        }
        var fetch = await db.PageFetches.AsNoTracking()
            .Where(f => f.PageId == pageId)
            .OrderByDescending(f => f.FetchedAt).ThenByDescending(f => f.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return fetch is null
            ? new RawResult.NeverFetched()
            : new RawResult.Found(new PageRawResponse(
                page.Id, page.SiteId, page.Url.Value, page.RemovedAt, fetch.Id, fetch.FetchedAt, fetch.FetchMode.ToString(),
                fetch.StatusCode, fetch.Headers, fetch.ETag, fetch.LastModified, fetch.RawHtml));
    }
}
