using Scraper.Domain.Crawling;
using Scraper.Domain.Pages;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>Builds crawl rows directly through the domain model (test setup only; the API never writes this way).</summary>
public sealed class TestData(PostgresDatabase database)
{
    /// <summary>A job in the given status with one task per entry of <paramref name="tasks"/>.</summary>
    public async Task<CrawlJob> JobAsync(string siteId, CrawlJobStatus status, DateTimeOffset requestedAt, params CrawlTaskStatus[] tasks)
    {
        var job = CrawlJob.Request(siteId, CrawlMode.Full, requestedAt);
        if (status != CrawlJobStatus.Pending)
        {
            job.Start(requestedAt);
        }
        switch (status)
        {
            case CrawlJobStatus.Completed: job.Complete(requestedAt.AddMinutes(5)); break;
            case CrawlJobStatus.Failed: job.Fail(requestedAt.AddMinutes(5)); break;
            case CrawlJobStatus.Cancelled: job.Cancel(requestedAt.AddMinutes(5)); break;
            default: break;
        }

        await using var db = database.CreateContext();
        db.CrawlJobs.Add(job);
        var baseUrl = await db.Sites.FindAsync(siteId) is { } site ? site.BaseUrl.Value : "http://testsite:8080/";
        for (var i = 0; i < tasks.Length; i++)
        {
            var url = NormalizedUrl.Create($"{baseUrl.TrimEnd('/')}/t/{job.Id:N}/{i}");
            var task = CrawlTask.Enqueue(job.Id, url, 0, requestedAt.AddSeconds(i));
            switch (tasks[i])
            {
                case CrawlTaskStatus.Queued:
                    break;
                case CrawlTaskStatus.InProgress:
                    task.BeginAttempt();
                    break;
                case CrawlTaskStatus.Failed:
                    task.BeginAttempt();
                    task.Fail($"HTTP 503 (task {i})");
                    break;
                case CrawlTaskStatus.DeadLettered:
                    task.BeginAttempt();
                    task.DeadLetter($"gave up after 1 attempts: HTTP 500 (task {i})", requestedAt.AddSeconds(i + 1));
                    break;
                case CrawlTaskStatus.Skipped:
                    task.BeginAttempt();
                    task.Skip("robots.txt disallows", requestedAt.AddSeconds(i + 1));
                    break;
                case CrawlTaskStatus.Succeeded:
                    var page = Page.Discover(siteId, url, requestedAt);
                    page.MarkSeen(requestedAt, 200, null, null);
                    db.Pages.Add(page);
                    task.BeginAttempt();
                    task.Succeed(page.Id, requestedAt.AddSeconds(i + 1));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(tasks));
            }
            db.CrawlTasks.Add(task);
        }
        await db.SaveChangesAsync();
        return job;
    }
}
