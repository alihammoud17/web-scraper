using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>
/// The open dead-letter entries for <c>GET /dlq</c>, crawl tasks, index jobs and query jobs: not retried since they were last
/// dead-lettered (work that fails again after a retry is dead-lettered again, which clears <c>retried_at</c>).
/// </summary>
public sealed class DlqQueries(ScraperDbContext db)
{
    public async Task<PagedResponse<DeadLetterResponse>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var open = db.DeadLetterEntries.AsNoTracking().Where(d => d.RetriedAt == null);
        var total = await open.CountAsync(cancellationToken);
        var items = await open
            .OrderByDescending(d => d.DeadLetteredAt).ThenByDescending(d => d.Id)
            .Skip(page.Offset).Take(page.PageSize)
            .GroupJoin(db.CrawlTasks, d => d.CrawlTaskId, t => t.Id, (d, tasks) => new { d, tasks })
            .SelectMany(x => x.tasks.DefaultIfEmpty(), (x, t) => new
            {
                x.d.Id,
                x.d.Kind,
                x.d.CrawlTaskId,
                CrawlJobId = t == null ? (Guid?)null : t.CrawlJobId,
                x.d.DocumentVersionId,
                x.d.QueryText,
                x.d.SiteId,
                x.d.Url,
                x.d.LastError,
                x.d.AttemptCount,
                x.d.DeadLetteredAt,
            })
            .ToListAsync(cancellationToken);
        return new PagedResponse<DeadLetterResponse>(
            [.. items.Select(d => new DeadLetterResponse(
                d.Id, d.Kind.ToString(), d.CrawlTaskId, d.CrawlJobId, d.DocumentVersionId, d.QueryText, d.SiteId, d.Url?.Value, d.LastError, d.AttemptCount,
                d.DeadLetteredAt))],
            page.Page, page.PageSize, total);
    }
}
