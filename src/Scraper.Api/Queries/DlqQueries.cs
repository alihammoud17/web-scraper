using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>
/// The open dead-letter entries for <c>GET /dlq</c>: not retried since they were last dead-lettered (a task that fails
/// again after a retry is dead-lettered again, which clears <c>retried_at</c>).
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
            .Join(db.CrawlTasks, d => d.CrawlTaskId, t => t.Id, (d, t) => new
            {
                d.Id,
                d.CrawlTaskId,
                t.CrawlJobId,
                d.SiteId,
                d.Url,
                d.LastError,
                d.AttemptCount,
                d.DeadLetteredAt,
            })
            .ToListAsync(cancellationToken);
        return new PagedResponse<DeadLetterResponse>(
            [.. items.Select(d => new DeadLetterResponse(
                d.Id, d.CrawlTaskId, d.CrawlJobId, d.SiteId, d.Url.Value, d.LastError, d.AttemptCount, d.DeadLetteredAt))],
            page.Page, page.PageSize, total);
    }
}
