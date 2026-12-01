using System.Net;
using System.Net.Http.Json;
using Scraper.Contracts;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

public sealed class PageRawTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    private ApiFactory? _factory;

    private HttpClient Viewer => (_factory ?? throw new InvalidOperationException("Not initialized.")).ClientAs(UserRole.Viewer);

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
    public async Task Returns_the_latest_fetch_with_its_details_and_raw_html()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var page = await new TestData(database).PageAsync($"http://testsite:8080/raw/{Guid.NewGuid():N}", false,
            (t, 200, "<html><body>first</body></html>"),
            (t.AddHours(1), 200, "<html><body><script>alert(1)</script>second</body></html>"));

        var raw = await Viewer.GetFromJsonAsync<PageRawResponse>($"/pages/{page.Id}/raw");

        Assert.NotNull(raw);
        Assert.Equal((page.Id, "testsite", page.Url.Value), (raw.PageId, raw.SiteId, raw.Url));
        Assert.Equal((t.AddHours(1), 200, "Http", "\"v200\""), (raw.FetchedAt, raw.StatusCode, raw.FetchMode, raw.ETag));
        Assert.Equal("<html><body><script>alert(1)</script>second</body></html>", raw.RawHtml); // as received, as a JSON string
        Assert.Equal("text/html; charset=utf-8", raw.Headers["content-type"]);
        Assert.Null(raw.RemovedAt);
    }

    [PostgresFact]
    public async Task The_body_is_json_never_html()
    {
        var page = await new TestData(database).PageAsync($"http://testsite:8080/raw/{Guid.NewGuid():N}", false, (DateTimeOffset.UtcNow, 200, "<p>x</p>"));

        var response = await Viewer.GetAsync($"/pages/{page.Id}/raw");

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [PostgresFact]
    public async Task A_removed_page_shows_when_it_was_removed()
    {
        var page = await new TestData(database).PageAsync($"http://testsite:8080/raw/{Guid.NewGuid():N}", true, (DateTimeOffset.UtcNow.AddDays(-1), 200, "<p>gone</p>"));

        var raw = await Viewer.GetFromJsonAsync<PageRawResponse>($"/pages/{page.Id}/raw");

        Assert.NotNull(raw!.RemovedAt);
    }

    [PostgresFact]
    public async Task Unknown_and_never_fetched_pages_are_404()
    {
        var unfetched = await new TestData(database).PageAsync($"http://testsite:8080/raw/{Guid.NewGuid():N}");

        var unknown = await Viewer.GetAsync($"/pages/{Guid.CreateVersion7()}/raw");
        var never = await Viewer.GetAsync($"/pages/{unfetched.Id}/raw");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, never.StatusCode);
        Assert.Contains("no recorded fetch", await never.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
