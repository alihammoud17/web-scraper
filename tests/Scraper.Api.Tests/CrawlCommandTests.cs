using System.Net;
using System.Net.Http.Json;
using Scraper.Application.Crawling;
using Scraper.Contracts;
using Scraper.Domain.Crawling;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Persistence.Stores;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>Starting and cancelling crawls through the API (the queue is the factory's in-memory fake).</summary>
public sealed class CrawlCommandTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    private ApiFactory? _factory;

    private ApiFactory Factory => _factory ?? throw new InvalidOperationException("Not initialized.");

    public Task InitializeAsync()
    {
        if (!string.IsNullOrEmpty(database.ConnectionString))
        {
            _factory = new ApiFactory(database.ConnectionString);
        }
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Starting_a_crawl_points_to_its_progress()
    {
        var response = await Factory.ClientAs(UserRole.Admin).PostAsJsonAsync(
            "/crawls", new StartCrawlRequest("testsite", Seeds: ["http://testsite:8080/pages/1"]));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var started = await response.Content.ReadFromJsonAsync<StartCrawlResponse>();
        Assert.Equal($"/crawls/{started!.JobId}", response.Headers.Location?.AbsolutePath);
        Assert.Contains(Factory.Queue.Published, m => m.JobId == started.JobId);

        var progress = await Factory.ClientAs(UserRole.Viewer).GetFromJsonAsync<CrawlProgressResponse>(response.Headers.Location);
        Assert.Equal(("Running", 1), (progress!.Status, progress.Tasks.Queued));
    }

    [PostgresFact]
    public async Task Cancelling_stops_a_crawl_once()
    {
        var job = await new TestData(database).JobAsync("testsite", CrawlJobStatus.Running, DateTimeOffset.UtcNow, CrawlTaskStatus.Queued);
        var admin = Factory.ClientAs(UserRole.Admin);

        var first = await admin.PostAsync($"/crawls/{job.Id}/cancel", null);
        var second = await admin.PostAsync($"/crawls/{job.Id}/cancel", null);
        var unknown = await admin.PostAsync($"/crawls/{Guid.CreateVersion7()}/cancel", null);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(new CancelCrawlResponse(job.Id, "Cancelled"), await first.Content.ReadFromJsonAsync<CancelCrawlResponse>());
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Contains("already Cancelled", await second.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var progress = await admin.GetFromJsonAsync<CrawlProgressResponse>($"/crawls/{job.Id}");
        Assert.Equal("Cancelled", progress!.Status);
        Assert.NotNull(progress.FinishedAt);
    }

    [PostgresFact]
    public async Task A_finished_crawl_cannot_be_cancelled()
    {
        var job = await new TestData(database).JobAsync("testsite", CrawlJobStatus.Completed, DateTimeOffset.UtcNow);

        var response = await Factory.ClientAs(UserRole.Admin).PostAsync($"/crawls/{job.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [PostgresFact]
    public async Task A_dead_letter_of_a_cancelled_crawl_cannot_be_retried()
    {
        var job = await new TestData(database).JobAsync("testsite", CrawlJobStatus.Running, DateTimeOffset.UtcNow, CrawlTaskStatus.InProgress);
        await using var db = database.CreateContext();
        var task = db.CrawlTasks.Single(t => t.CrawlJobId == job.Id);
        await new PostgresCrawlStore(db).RecordDeadLetterAsync(
            new DeadLetterNotice(new CrawlTaskMessage(task.Id, job.Id, "testsite", task.Url.Value, 0, 4), "HTTP 500"), DateTimeOffset.UtcNow, CancellationToken.None);
        var entryId = db.DeadLetterEntries.Single(d => d.CrawlTaskId == task.Id).Id;
        var admin = Factory.ClientAs(UserRole.Admin);

        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync($"/crawls/{job.Id}/cancel", null)).StatusCode);
        var retry = await admin.PostAsync($"/dlq/{entryId}/retry", null);

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        Assert.Contains("was cancelled", await retry.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(Factory.Queue.Published, m => m.TaskId == task.Id);
    }
}
