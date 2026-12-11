using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Scraper.Contracts;
using Scraper.Domain.Crawling;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

public sealed class DlqTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncLifetime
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
    public async Task Lists_open_entries_then_a_retry_takes_one_off_the_list()
    {
        var data = new TestData(database);
        var older = await data.DeadLetterAsync("gave up after 4 attempts: HTTP 500", DateTimeOffset.UtcNow.AddMinutes(-2));
        var newer = await data.DeadLetterAsync("Bot challenge", DateTimeOffset.UtcNow.AddMinutes(-1));
        var admin = Factory.ClientAs(UserRole.Admin);

        var before = await admin.GetFromJsonAsync<PagedResponse<DeadLetterResponse>>("/dlq?pageSize=100");
        var mine = before!.Items.Where(d => d.Id == older.EntryId || d.Id == newer.EntryId).ToList();
        Assert.Equal([newer.EntryId, older.EntryId], mine.Select(d => d.Id)); // newest first
        var entry = mine[1];
        Assert.Equal(("Crawl", older.TaskId, older.Job.Id, null, "testsite", 4, "gave up after 4 attempts: HTTP 500"),
            (entry.Kind, entry.TaskId, entry.CrawlJobId, entry.DocumentVersionId, entry.SiteId, entry.AttemptCount, entry.LastError));
        Assert.StartsWith("http://testsite:8080/", entry.Url, StringComparison.Ordinal);

        var retry = await admin.PostAsync($"/dlq/{older.EntryId}/retry", null);
        var again = await admin.PostAsync($"/dlq/{older.EntryId}/retry", null);
        var after = await admin.GetFromJsonAsync<PagedResponse<DeadLetterResponse>>("/dlq?pageSize=100");

        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.DoesNotContain(after!.Items, d => d.Id == older.EntryId);
        Assert.Contains(after.Items, d => d.Id == newer.EntryId);
        Assert.Equal(before.Total - 1, after.Total);
        Assert.Contains(Factory.Queue.Published, m => m.TaskId == older.TaskId && m.Attempt == 1);
        await using var db = database.CreateContext();
        Assert.Equal(CrawlJobStatus.Running, (await db.CrawlJobs.SingleAsync(j => j.Id == older.Job.Id)).Status); // reopened
    }

    [PostgresFact]
    public async Task An_index_job_entry_is_listed_without_a_task_and_its_retry_queues_the_job_again()
    {
        var data = new TestData(database);
        var (versionId, entryId) = await data.IndexDeadLetterAsync("gave up after 5 attempts: connection refused", DateTimeOffset.UtcNow);
        var admin = Factory.ClientAs(UserRole.Admin);

        var list = await admin.GetFromJsonAsync<PagedResponse<DeadLetterResponse>>("/dlq?pageSize=100");
        var entry = Assert.Single(list!.Items, d => d.Id == entryId);
        Assert.Equal(("Index", null, null, versionId, "testsite"), (entry.Kind, entry.TaskId, entry.CrawlJobId, entry.DocumentVersionId, entry.SiteId));

        var retry = await admin.PostAsync($"/dlq/{entryId}/retry", null);
        var again = await admin.PostAsync($"/dlq/{entryId}/retry", null);

        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Contains(Factory.IndexQueue.Published, m => m == new Scraper.Application.Ai.IndexJobMessage(versionId, 1));
    }

    [PostgresFact]
    public async Task A_query_job_entry_is_listed_with_its_question_and_cannot_be_retried()
    {
        var entryId = await new TestData(database).QueryDeadLetterAsync("how do I use withCredentials?", "HttpRequestException: refused", DateTimeOffset.UtcNow);
        var admin = Factory.ClientAs(UserRole.Admin);

        var list = await admin.GetFromJsonAsync<PagedResponse<DeadLetterResponse>>("/dlq?pageSize=100");
        var entry = Assert.Single(list!.Items, d => d.Id == entryId);
        Assert.Equal(("Query", "how do I use withCredentials?", null, null, null, null),
            (entry.Kind, entry.QueryText, entry.TaskId, entry.DocumentVersionId, entry.SiteId, entry.Url));

        var retry = await admin.PostAsync($"/dlq/{entryId}/retry", null);

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        Assert.Contains(list.Items, d => d.Id == entryId); // still open: a query entry is never retried
    }

    [PostgresFact]
    public async Task An_unknown_entry_is_404()
    {
        var response = await Factory.ClientAs(UserRole.Admin).PostAsync($"/dlq/{Guid.CreateVersion7()}/retry", null);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [PostgresFact]
    public async Task Pages_through_the_entries()
    {
        var data = new TestData(database);
        for (var i = 0; i < 3; i++)
        {
            await data.DeadLetterAsync($"error {i}", DateTimeOffset.UtcNow.AddSeconds(-i));
        }
        var admin = Factory.ClientAs(UserRole.Admin);

        var all = await admin.GetFromJsonAsync<PagedResponse<DeadLetterResponse>>("/dlq?pageSize=100");
        var first = await admin.GetFromJsonAsync<PagedResponse<DeadLetterResponse>>("/dlq?pageSize=2&page=1");
        var second = await admin.GetFromJsonAsync<PagedResponse<DeadLetterResponse>>("/dlq?pageSize=2&page=2");
        var bad = await admin.GetAsync("/dlq?pageSize=101");

        Assert.Equal(all!.Items.Take(4).Select(d => d.Id), first!.Items.Concat(second!.Items).Select(d => d.Id));
        Assert.Equal(all.Total, first.Total);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }
}
