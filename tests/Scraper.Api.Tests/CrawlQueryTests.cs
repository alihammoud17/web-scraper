using System.Net;
using System.Net.Http.Json;
using Scraper.Contracts;
using Scraper.Domain.Crawling;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>Four crawls, written once for all the tests of <see cref="CrawlQueryTests"/>.</summary>
public sealed class CrawlQueryFixture : IAsyncLifetime
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    public PostgresDatabase Database { get; } = new();

    public ApiFactory? Factory { get; private set; }

    public CrawlJob Mixed { get; private set; } = null!;

    public CrawlJob Docs { get; private set; } = null!;

    public CrawlJob Cancelled { get; private set; } = null!;

    public CrawlJob Failing { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Database.InitializeAsync();
        if (string.IsNullOrEmpty(Database.ConnectionString))
        {
            return;
        }
        Factory = new ApiFactory(Database.ConnectionString);
        var data = new TestData(Database);
        Mixed = await data.JobAsync("testsite", CrawlJobStatus.Running, T0,
            CrawlTaskStatus.Queued, CrawlTaskStatus.Queued, CrawlTaskStatus.InProgress, CrawlTaskStatus.Succeeded,
            CrawlTaskStatus.Failed, CrawlTaskStatus.DeadLettered, CrawlTaskStatus.Skipped);
        Docs = await data.JobAsync("jenkins-io", CrawlJobStatus.Completed, T0.AddHours(1),
            CrawlTaskStatus.Succeeded, CrawlTaskStatus.Succeeded, CrawlTaskStatus.Succeeded);
        Cancelled = await data.JobAsync("testsite", CrawlJobStatus.Cancelled, T0.AddHours(2));
        Failing = await data.JobAsync("testsite", CrawlJobStatus.Running, T0.AddHours(3), [.. Enumerable.Repeat(CrawlTaskStatus.Failed, 55)]);
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }
        await Database.DisposeAsync();
    }
}

/// <summary><c>GET /crawls</c> and <c>GET /crawls/{id}</c> over one fixed set of four crawls (read-only tests).</summary>
public sealed class CrawlQueryTests(CrawlQueryFixture fixture) : IClassFixture<CrawlQueryFixture>
{
    private CrawlJob Mixed => fixture.Mixed;

    private CrawlJob Docs => fixture.Docs;

    private CrawlJob CancelledJob => fixture.Cancelled;

    private CrawlJob Failing => fixture.Failing;

    private HttpClient Viewer => (fixture.Factory ?? throw new InvalidOperationException("Not initialized.")).ClientAs(UserRole.Viewer);

    [PostgresFact]
    public async Task Lists_every_crawl_newest_first_with_counts_per_status()
    {
        var page = await Viewer.GetFromJsonAsync<PagedResponse<CrawlSummary>>("/crawls");

        Assert.NotNull(page);
        Assert.Equal(4, page.Total);
        Assert.Equal([Failing.Id, CancelledJob.Id, Docs.Id, Mixed.Id], page.Items.Select(c => c.Id));
        Assert.Equal(new TaskStatusCounts(2, 1, 1, 1, 1, 1, 7), page.Items.Single(c => c.Id == Mixed.Id).Tasks);
        Assert.Equal(new TaskStatusCounts(0, 0, 3, 0, 0, 0, 3), page.Items.Single(c => c.Id == Docs.Id).Tasks);
        Assert.Equal(new TaskStatusCounts(0, 0, 0, 0, 0, 0, 0), page.Items.Single(c => c.Id == CancelledJob.Id).Tasks);
        var docs = page.Items.Single(c => c.Id == Docs.Id);
        Assert.Equal(("jenkins-io", "Full", "Completed"), (docs.SiteId, docs.Mode, docs.Status));
    }

    [PostgresFact]
    public async Task Filters_by_site_and_by_status_name()
    {
        var bySite = await Viewer.GetFromJsonAsync<PagedResponse<CrawlSummary>>("/crawls?site=jenkins-io");
        var byStatus = await Viewer.GetFromJsonAsync<PagedResponse<CrawlSummary>>("/crawls?status=cancelled");
        var both = await Viewer.GetFromJsonAsync<PagedResponse<CrawlSummary>>("/crawls?site=testsite&status=Running");

        Assert.Equal([Docs.Id], bySite!.Items.Select(c => c.Id));
        Assert.Equal([CancelledJob.Id], byStatus!.Items.Select(c => c.Id));
        Assert.Equal([Failing.Id, Mixed.Id], both!.Items.Select(c => c.Id));
    }

    [PostgresTheory]
    [InlineData("/crawls?status=Stopped", "status")]
    [InlineData("/crawls?status=2", "status")]
    [InlineData("/crawls?page=0", "page")]
    [InlineData("/crawls?pageSize=0", "pageSize")]
    [InlineData("/crawls?pageSize=101", "pageSize")]
    public async Task Bad_filters_and_paging_are_validation_problems(string url, string field)
    {
        var response = await Viewer.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Pages_through_the_list()
    {
        var second = await Viewer.GetFromJsonAsync<PagedResponse<CrawlSummary>>("/crawls?pageSize=3&page=2");
        var beyond = await Viewer.GetFromJsonAsync<PagedResponse<CrawlSummary>>("/crawls?pageSize=3&page=3");
        var defaults = await Viewer.GetFromJsonAsync<PagedResponse<CrawlSummary>>("/crawls");

        Assert.Equal([Mixed.Id], second!.Items.Select(c => c.Id));
        Assert.Equal((2, 3, 4), (second.Page, second.PageSize, second.Total));
        Assert.Equal((0, 4), (beyond!.Items.Count, beyond.Total));
        Assert.Equal((1, 20), (defaults!.Page, defaults.PageSize));
    }

    [PostgresFact]
    public async Task Progress_shows_counts_and_the_failing_tasks()
    {
        var progress = await Viewer.GetFromJsonAsync<CrawlProgressResponse>($"/crawls/{Mixed.Id}");

        Assert.NotNull(progress);
        Assert.Equal(new TaskStatusCounts(2, 1, 1, 1, 1, 1, 7), progress.Tasks);
        Assert.Equal(2, progress.ErrorCount);
        Assert.Equal(["DeadLettered", "Failed"], progress.Errors.Select(e => e.Status).Order());
        Assert.All(progress.Errors, e => Assert.False(string.IsNullOrEmpty(e.LastError)));
        Assert.Contains(progress.Errors, e => e.LastError!.StartsWith("gave up after", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task Progress_lists_at_most_50_errors_but_counts_them_all()
    {
        var progress = await Viewer.GetFromJsonAsync<CrawlProgressResponse>($"/crawls/{Failing.Id}");

        Assert.Equal((55, 50), (progress!.ErrorCount, progress.Errors.Count));
    }

    [PostgresFact]
    public async Task An_unknown_crawl_is_404()
    {
        var response = await Viewer.GetAsync($"/crawls/{Guid.CreateVersion7()}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
