using Microsoft.EntityFrameworkCore;
using Scraper.Application.Ai;
using Scraper.Application.Content;
using Scraper.Application.Crawling;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Pages;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Persistence.Stores;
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

    /// <summary>A page with one fetch per entry (each from its own crawl task), optionally marked removed afterwards.</summary>
    public async Task<Page> PageAsync(string url, bool removed = false, params (DateTimeOffset At, int Status, string? Html)[] fetches)
    {
        await using var db = database.CreateContext();
        var page = Page.Discover("testsite", NormalizedUrl.Create(url), fetches.Length > 0 ? fetches[0].At : DateTimeOffset.UtcNow);
        db.Pages.Add(page);
        foreach (var (at, status, html) in fetches)
        {
            var job = CrawlJob.Request("testsite", CrawlMode.Full, at);
            job.Start(at);
            var task = CrawlTask.Enqueue(job.Id, page.Url, 0, at);
            task.BeginAttempt();
            task.Succeed(page.Id, at);
            db.CrawlJobs.Add(job);
            db.CrawlTasks.Add(task);
            db.PageFetches.Add(PageFetch.Record(
                page.Id, task.Id, at, FetchMode.Http, status,
                new Dictionary<string, string> { ["Content-Type"] = "text/html; charset=utf-8" }, $"\"v{status}\"", null, html));
            page.MarkSeen(at, status, null, null);
        }
        if (removed)
        {
            page.MarkRemoved(DateTimeOffset.UtcNow, 404);
        }
        await db.SaveChangesAsync();
        return page;
    }

    /// <summary>A dead-lettered task (written through the real store), in a job that is then completed.</summary>
    public async Task<(CrawlJob Job, Guid TaskId, Guid EntryId)> DeadLetterAsync(string error, DateTimeOffset at)
    {
        var job = await JobAsync("testsite", CrawlJobStatus.Running, at, CrawlTaskStatus.InProgress);
        await using var db = database.CreateContext();
        var task = db.CrawlTasks.Single(t => t.CrawlJobId == job.Id);
        var store = new PostgresCrawlStore(db);
        await store.RecordDeadLetterAsync(
            new DeadLetterNotice(new CrawlTaskMessage(task.Id, job.Id, "testsite", task.Url.Value, 0, 4), error), at, CancellationToken.None);
        await store.TryCompleteJobAsync(job.Id, CancellationToken.None);
        return (job, task.Id, db.DeadLetterEntries.Single(d => d.CrawlTaskId == task.Id).Id);
    }

    /// <summary>An index job's dead letter (written through the real store) for a new version of a new page.</summary>
    public async Task<(Guid VersionId, Guid EntryId)> IndexDeadLetterAsync(string error, DateTimeOffset at)
    {
        var url = $"http://testsite:8080/editable/{Guid.NewGuid():N}";
        await DocumentAsync("testsite", url, "Indexed", [ContentBlock.Paragraph("A paragraph to index.")], at);
        await using var db = database.CreateContext();
        var pageId = db.Pages.Single(p => p.SiteId == "testsite" && p.Url == NormalizedUrl.Create(url)).Id;
        var versionId = db.Documents.Single(d => d.PageId == pageId).CurrentVersionId!.Value;
        await new PostgresCrawlStore(db).RecordIndexDeadLetterAsync(
            new IndexDeadLetterNotice(new IndexJobMessage(versionId, 5), error), at, CancellationToken.None);
        return (versionId, db.DeadLetterEntries.Single(d => d.DocumentVersionId == versionId).Id);
    }

    /// <summary>
    /// Stores <paramref name="vector"/> as the <paramref name="model"/> embedding of every Structure chunk of the document's
    /// current version, as an index job would (P17's hybrid search reads them).
    /// </summary>
    public async Task EmbedAsync(Guid documentId, string model, float[] vector)
    {
        await using var db = database.CreateContext();
        var versionId = db.Documents.Single(d => d.Id == documentId).CurrentVersionId!.Value;
        var hashes = db.Database.SqlQuery<string>($"""
            SELECT content_hash AS "Value" FROM chunks WHERE document_version_id = {versionId} AND chunker = 'Structure'
            """).ToList();
        await new PostgresEmbeddingStore(db).SaveAsync(model, [.. hashes.Select(h => new ChunkEmbedding(h, vector))], CancellationToken.None);
    }

    /// <summary>A failed query job's dead letter (P17): the question, no site or URL. Returns the entry's id.</summary>
    public async Task<Guid> QueryDeadLetterAsync(string question, string error, DateTimeOffset at)
    {
        var job = new QueryEmbeddingJob(Guid.CreateVersion7(), question, at);
        await using var db = database.CreateContext();
        await new PostgresCrawlStore(db).RecordQueryDeadLetterAsync(new QueryDeadLetterNotice(job, error), at, CancellationToken.None);
        return db.DeadLetterEntries.Single(d => d.QueryId == job.Id).Id;
    }

    /// <summary>
    /// Crawls <paramref name="url"/> once more (a new job) and stores the content through the real store, as a worker does:
    /// a new version when the content changed. Returns the document's id.
    /// </summary>
    public async Task<Guid> DocumentAsync(
        string siteId, string url, string title, IReadOnlyList<Block> blocks, DateTimeOffset at, ContentMetrics? metrics = null,
        SiteFields? fields = null)
    {
        var candidate = new DocumentCandidate(
            siteId, NormalizedUrl.Create(url), DocumentKind.Page, title, null, fields ?? new TestSiteFields(), blocks, metrics, at);
        var valid = new DocumentValidator().Validate(candidate) as ValidationResult.Valid
            ?? throw new InvalidOperationException("Test document is invalid.");
        await CompleteAsync(siteId, url, at, TaskOutcome.Succeeded, 200, new TaskContent.Document(valid.Document));
        await using var db = database.CreateContext();
        var pageId = db.Pages.Single(p => p.SiteId == siteId && p.Url == NormalizedUrl.Create(url)).Id;
        return db.Documents.Single(d => d.PageId == pageId).Id;
    }

    /// <summary>The page answers 404 on a later crawl: it is marked removed (nothing is deleted).</summary>
    public Task RemoveAsync(string siteId, string url, DateTimeOffset at) =>
        CompleteAsync(siteId, url, at, TaskOutcome.PageRemoved, 404, new TaskContent.None());

    private async Task CompleteAsync(string siteId, string url, DateTimeOffset at, TaskOutcome outcome, int status, TaskContent content)
    {
        var job = CrawlJob.Request(siteId, CrawlMode.Incremental, at);
        job.Start(at);
        var task = CrawlTask.Enqueue(job.Id, NormalizedUrl.Create(url), 0, at);
        await using var db = database.CreateContext();
        var store = new PostgresCrawlStore(db);
        await store.CreateJobAsync(job, [task], CancellationToken.None);
        await store.CompleteTaskAsync(new TaskCompletion(
            new CrawlTaskMessage(task.Id, job.Id, siteId, task.Url.Value, 0, 1), outcome,
            new FetchResult(status, new Dictionary<string, string> { ["content-type"] = "text/html" }, "<html></html>", null, null, null, null, TimeSpan.Zero),
            FetchMode.Http, [], [], null, at, content), CancellationToken.None);
    }
}
