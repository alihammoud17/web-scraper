using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Domain.Crawling;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Api.Queries;

/// <summary>Read-only views of crawls for <c>GET /crawls</c> and <c>GET /crawls/{id}</c> (plan decision 4: reads query the context).</summary>
public sealed class CrawlQueries(ScraperDbContext db)
{
    public const int MaxErrors = 50;

    private static readonly CrawlTaskStatus[] ErrorStatuses = [CrawlTaskStatus.Failed, CrawlTaskStatus.DeadLettered];

    public async Task<PagedResponse<CrawlSummary>> ListAsync(string? siteId, CrawlJobStatus? status, PageRequest page, CancellationToken cancellationToken)
    {
        var jobs = db.CrawlJobs.AsNoTracking();
        if (siteId is not null)
        {
            jobs = jobs.Where(j => j.SiteId == siteId);
        }
        if (status is { } wanted)
        {
            jobs = jobs.Where(j => j.Status == wanted);
        }
        var total = await jobs.CountAsync(cancellationToken);
        var items = await jobs.OrderByDescending(j => j.RequestedAt).ThenByDescending(j => j.Id)
            .Skip(page.Offset).Take(page.PageSize).ToListAsync(cancellationToken);

        // One grouped query for the whole page (the (crawl_job_id, status) index serves it), not one per job.
        var counts = await CountsAsync([.. items.Select(j => j.Id)], cancellationToken);
        return new PagedResponse<CrawlSummary>(
            [.. items.Select(j => new CrawlSummary(
                j.Id, j.SiteId, j.Mode.ToString(), j.Status.ToString(), j.RequestedAt, j.StartedAt, j.FinishedAt, CountsOf(counts, j.Id)))],
            page.Page, page.PageSize, total);
    }

    public async Task<CrawlProgressResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await db.CrawlJobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id, cancellationToken);
        if (job is null)
        {
            return null;
        }
        var counts = await CountsAsync([id], cancellationToken);
        var failing = db.CrawlTasks.AsNoTracking().Where(t => t.CrawlJobId == id && ErrorStatuses.Contains(t.Status));
        var errorCount = await failing.CountAsync(cancellationToken);
        var errors = await failing
            .OrderByDescending(t => t.CompletedAt ?? t.EnqueuedAt).ThenByDescending(t => t.Id)
            .Take(MaxErrors)
            .Select(t => new { t.Id, t.Url, t.Status, t.AttemptCount, t.LastError, t.CompletedAt })
            .ToListAsync(cancellationToken);
        return new CrawlProgressResponse(
            job.Id, job.SiteId, job.Mode.ToString(), job.Status.ToString(), job.RequestedAt, job.StartedAt, job.FinishedAt,
            CountsOf(counts, id), errorCount,
            [.. errors.Select(e => new CrawlTaskError(e.Id, e.Url.Value, e.Status.ToString(), e.AttemptCount, e.LastError, e.CompletedAt))]);
    }

    private async Task<Dictionary<(Guid JobId, CrawlTaskStatus Status), int>> CountsAsync(Guid[] jobIds, CancellationToken cancellationToken)
    {
        var rows = await db.CrawlTasks.AsNoTracking()
            .Where(t => jobIds.Contains(t.CrawlJobId))
            .GroupBy(t => new { t.CrawlJobId, t.Status })
            .Select(g => new { g.Key.CrawlJobId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => (r.CrawlJobId, r.Status), r => r.Count);
    }

    private static TaskStatusCounts CountsOf(Dictionary<(Guid JobId, CrawlTaskStatus Status), int> counts, Guid jobId)
    {
        int Of(CrawlTaskStatus status) => counts.GetValueOrDefault((jobId, status));
        var all = Enum.GetValues<CrawlTaskStatus>().Sum(Of);
        return new TaskStatusCounts(
            Of(CrawlTaskStatus.Queued), Of(CrawlTaskStatus.InProgress), Of(CrawlTaskStatus.Succeeded), Of(CrawlTaskStatus.Failed),
            Of(CrawlTaskStatus.DeadLettered), Of(CrawlTaskStatus.Skipped), all);
    }
}
