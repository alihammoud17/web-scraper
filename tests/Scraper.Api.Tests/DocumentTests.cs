using System.Net;
using System.Net.Http.Json;
using Scraper.Application.Content;
using Scraper.Contracts;
using Scraper.Domain.Content;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>Three documents written through the real store once: one with two versions, one on another site, one removed.</summary>
public sealed class DocumentFixture : IAsyncLifetime
{
    public static readonly DateTimeOffset T0 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    public PostgresDatabase Database { get; } = new();

    public ApiFactory? Factory { get; private set; }

    public Guid Pipeline { get; private set; }

    public Guid Other { get; private set; }

    public Guid Gone { get; private set; }

    public static IReadOnlyList<Block> PipelineBlocks(string text) =>
    [
        ContentBlock.Heading("Declarative Pipeline", 1),
        ContentBlock.Paragraph(text),
        new TableBlock("Options", ["Option", "Default"], [["timeout", "none"], ["retry", "0"]]),
        ContentBlock.Code("pipeline {\n  agent any\n}", "groovy"),
        ContentBlock.List(["agent", "stages"], ordered: true),
    ];

    public async Task InitializeAsync()
    {
        await Database.InitializeAsync();
        if (string.IsNullOrEmpty(Database.ConnectionString))
        {
            return;
        }
        Factory = new ApiFactory(Database.ConnectionString);
        var data = new TestData(Database);
        Pipeline = await data.DocumentAsync("testsite", "http://testsite:8080/docs/pipeline", "Declarative Pipeline",
            PipelineBlocks("First text."), T0, new ContentMetrics(Likes: 3));
        await data.DocumentAsync("testsite", "http://testsite:8080/docs/pipeline", "Declarative Pipeline",
            PipelineBlocks("Changed text."), T0.AddDays(1), new ContentMetrics(Likes: 5));
        Other = await data.DocumentAsync("testsite-versions", "http://testsite-versions:8080/editable/a", "Other site",
            [ContentBlock.Paragraph("On another site.")], T0.AddDays(2));
        Gone = await data.DocumentAsync("testsite", "http://testsite:8080/docs/gone", "Gone page",
            [ContentBlock.Paragraph("Soon removed.")], T0.AddDays(3));
        await data.RemoveAsync("testsite", "http://testsite:8080/docs/gone", T0.AddDays(4));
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

public sealed class DocumentTests(DocumentFixture fixture) : IClassFixture<DocumentFixture>
{
    private static readonly DateTimeOffset T0 = DocumentFixture.T0;

    private HttpClient Viewer => (fixture.Factory ?? throw new InvalidOperationException("Not initialized.")).ClientAs(UserRole.Viewer);

    [PostgresFact]
    public async Task Lists_documents_most_recently_changed_first()
    {
        var page = await Viewer.GetFromJsonAsync<PagedResponse<DocumentSummary>>("/documents");

        Assert.Equal([fixture.Gone, fixture.Other, fixture.Pipeline], page!.Items.Select(d => d.Id));
        Assert.Equal(3, page.Total);
        var pipeline = page.Items[2];
        Assert.Equal(("testsite", "Declarative Pipeline", "active", 2, T0.AddDays(1)),
            (pipeline.SiteId, pipeline.Title, pipeline.Status, pipeline.CurrentVersion, pipeline.ChangedAt));
        Assert.Equal(("removed", true), (page.Items[0].Status, page.Items[0].RemovedAt is not null));
    }

    [PostgresTheory]
    [InlineData("site=testsite", new[] { "Gone", "Pipeline" })]
    [InlineData("site=testsite-versions", new[] { "Other" })]
    [InlineData("status=active", new[] { "Other", "Pipeline" })]
    [InlineData("status=Removed", new[] { "Gone" })]
    [InlineData("site=testsite&status=active", new[] { "Pipeline" })]
    [InlineData("from=2026-11-22T10:00:00Z", new[] { "Gone", "Other" })]
    [InlineData("to=2026-11-22T10:00:00Z", new[] { "Pipeline" })]
    [InlineData("from=2026-11-21T00:00:00Z&to=2026-11-23T00:00:00Z", new[] { "Other", "Pipeline" })]
    public async Task Filters_by_site_status_and_change_date(string query, string[] expected)
    {
        var page = await Viewer.GetFromJsonAsync<PagedResponse<DocumentSummary>>($"/documents?{query}");

        Assert.Equal(expected.Select(Id), page!.Items.Select(d => d.Id));
        Assert.Equal(expected.Length, page.Total);
    }

    [PostgresTheory]
    [InlineData("status=deleted", "status")]
    [InlineData("from=2026-11-23T00:00:00Z&to=2026-11-22T00:00:00Z", "to")]
    [InlineData("pageSize=101", "pageSize")]
    public async Task Bad_filters_are_validation_problems(string query, string field)
    {
        var response = await Viewer.GetAsync($"/documents?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task A_date_that_is_not_a_date_is_a_400()
    {
        var response = await Viewer.GetAsync("/documents?from=yesterday");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [PostgresFact]
    public async Task Pages_through_the_documents()
    {
        var second = await Viewer.GetFromJsonAsync<PagedResponse<DocumentSummary>>("/documents?pageSize=2&page=2");
        var beyond = await Viewer.GetFromJsonAsync<PagedResponse<DocumentSummary>>("/documents?pageSize=2&page=3");

        Assert.Equal([fixture.Pipeline], second!.Items.Select(d => d.Id));
        Assert.Equal((2, 2, 3), (second.Page, second.PageSize, second.Total));
        Assert.Empty(beyond!.Items);
    }

    [PostgresFact]
    public async Task A_document_has_its_current_version_blocks_fields_and_metrics()
    {
        var document = await Viewer.GetFromJsonAsync<DocumentResponse>($"/documents/{fixture.Pipeline}");

        Assert.NotNull(document);
        Assert.Equal((2, "Declarative Pipeline", "active", "Page"), (document.VersionNumber, document.Title, document.Status, document.Kind));
        Assert.Equal(["heading", "paragraph", "table", "code", "list"], document.Blocks.Select(b => b.Type));
        Assert.Equal([0, 1, 2, 3, 4], document.Blocks.Select(b => b.Ordinal));
        Assert.Equal((1, "Declarative Pipeline"), (document.Blocks[0].HeadingLevel, document.Blocks[0].Text));
        Assert.Equal("Changed text.", document.Blocks[1].Text);
        Assert.Equal("Options", document.Blocks[2].Caption);
        Assert.Equal(["Option", "Default"], document.Blocks[2].Header!);
        Assert.Equal(["retry", "0"], document.Blocks[2].Rows![1]);
        Assert.Equal(("groovy", "pipeline {\n  agent any\n}"), (document.Blocks[3].Language, document.Blocks[3].Text));
        Assert.True(document.Blocks[4].Ordered);
        Assert.Equal(["agent", "stages"], document.Blocks[4].Items!);
        Assert.Equal("testsite", document.SiteFields.GetProperty("site").GetString());
        Assert.Equal(5, document.LatestMetrics?.Likes);
        Assert.Equal(64, document.ContentHash.Length);
        Assert.Equal("http://testsite:8080/docs/pipeline", document.Url);
    }

    [PostgresFact]
    public async Task A_removed_document_is_still_readable()
    {
        var document = await Viewer.GetFromJsonAsync<DocumentResponse>($"/documents/{fixture.Gone}");

        Assert.Equal("removed", document!.Status);
        Assert.Equal(T0.AddDays(4), document.RemovedAt);
    }

    [PostgresFact]
    public async Task The_version_history_is_newest_first_and_marks_the_current_one()
    {
        var versions = await Viewer.GetFromJsonAsync<List<DocumentVersionSummary>>($"/documents/{fixture.Pipeline}/versions");

        Assert.NotNull(versions);
        Assert.Equal([2, 1], versions.Select(v => v.VersionNumber));
        Assert.Equal([true, false], versions.Select(v => v.IsCurrent));
        Assert.Equal([5, 5], versions.Select(v => v.BlockCount));
        Assert.Equal([T0.AddDays(1), T0], versions.Select(v => v.CapturedAt));
        Assert.NotEqual(versions[0].ContentHash, versions[1].ContentHash);
    }

    [PostgresFact]
    public async Task One_version_comes_with_its_own_blocks()
    {
        var first = await Viewer.GetFromJsonAsync<DocumentVersionResponse>($"/documents/{fixture.Pipeline}/versions/1");
        var second = await Viewer.GetFromJsonAsync<DocumentVersionResponse>($"/documents/{fixture.Pipeline}/versions/2");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal((1, false, T0), (first.VersionNumber, first.IsCurrent, first.CapturedAt));
        Assert.Equal((2, true), (second.VersionNumber, second.IsCurrent));
        Assert.Equal("First text.", first.Blocks[1].Text);
        Assert.Equal("Changed text.", second.Blocks[1].Text);
        Assert.Equal(["heading", "paragraph", "table", "code", "list"], first.Blocks.Select(b => b.Type));
        Assert.Equal(fixture.Pipeline, first.DocumentId);
        Assert.NotEqual(first.ContentHash, second.ContentHash);
    }

    [PostgresFact]
    public async Task An_unknown_version_or_document_is_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Viewer.GetAsync($"/documents/{fixture.Pipeline}/versions/3")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Viewer.GetAsync($"/documents/{Guid.CreateVersion7()}/versions/1")).StatusCode);
    }

    [PostgresFact]
    public async Task Metrics_snapshots_come_newest_first_with_a_limit()
    {
        var all = await Viewer.GetFromJsonAsync<List<MetricsDto>>($"/documents/{fixture.Pipeline}/metrics");
        var latest = await Viewer.GetFromJsonAsync<List<MetricsDto>>($"/documents/{fixture.Pipeline}/metrics?limit=1");
        var none = await Viewer.GetFromJsonAsync<List<MetricsDto>>($"/documents/{fixture.Other}/metrics");

        Assert.NotNull(all);
        Assert.Equal([5L, 3L], all.Select(m => m.Likes));
        Assert.Equal([T0.AddDays(1), T0], all.Select(m => m.CapturedAt));
        Assert.Equal([5L], latest!.Select(m => m.Likes));
        Assert.Empty(none!);
    }

    [PostgresTheory]
    [InlineData("limit=0")]
    [InlineData("limit=201")]
    public async Task A_metrics_limit_out_of_range_is_a_400(string query)
    {
        var response = await Viewer.GetAsync($"/documents/{fixture.Pipeline}/metrics?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"limit\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Metrics_of_an_unknown_document_are_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Viewer.GetAsync($"/documents/{Guid.CreateVersion7()}/metrics")).StatusCode);
    }

    [PostgresFact]
    public async Task Unknown_documents_are_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Viewer.GetAsync($"/documents/{Guid.CreateVersion7()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Viewer.GetAsync($"/documents/{Guid.CreateVersion7()}/versions")).StatusCode);
    }

    private Guid Id(string name) => name switch
    {
        "Pipeline" => fixture.Pipeline,
        "Other" => fixture.Other,
        "Gone" => fixture.Gone,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}
