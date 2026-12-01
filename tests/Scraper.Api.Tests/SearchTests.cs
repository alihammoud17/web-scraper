using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Scraper.Contracts;
using Scraper.Domain.Content;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>Documents written through the real store (so the store computes their search vectors), once for all tests.</summary>
public sealed class SearchFixture : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    // Equal-length filler, so length normalization doesn't decide the ranking test.
    private const string Filler = "Jobs run on agents and report results back to the controller for every build.";

    public PostgresDatabase Database { get; } = new();

    public ApiFactory? Factory { get; private set; }

    public Dictionary<string, Guid> Ids { get; } = [];

    public async Task InitializeAsync()
    {
        await Database.InitializeAsync();
        if (string.IsNullOrEmpty(Database.ConnectionString))
        {
            return;
        }
        Factory = new ApiFactory(Database.ConnectionString);
        var data = new TestData(Database);
        async Task Add(string key, string title, Block[] blocks, string site = "testsite", int minutes = 0) =>
            Ids[key] = await data.DocumentAsync(site, Url(site, key), title, blocks, T0.AddMinutes(minutes));

        // Ranking: the same rare word in the title, in a heading, or in the body only.
        await Add("in-title", "Zephyrine agents", [ContentBlock.Heading("Overview", 2), ContentBlock.Paragraph(Filler)]);
        await Add("in-heading", "Build agents", [ContentBlock.Heading("Zephyrine", 2), ContentBlock.Paragraph(Filler)]);
        await Add("in-body", "Build agents", [ContentBlock.Heading("Overview", 2), ContentBlock.Paragraph("Zephyrine " + Filler)]);

        // Code blocks: a Jenkinsfile and a Tekton YAML.
        await Add("jenkinsfile", "Using credentials", [
            ContentBlock.Paragraph("Bind secrets in a pipeline step."),
            ContentBlock.Code("withCredentials([usernamePassword(credentialsId: 'nexus')]) {\n  docker.image('maven:3.9').inside { sh 'mvn -B deploy' }\n}", "groovy"),
        ]);
        await Add("tekton-yaml", "A Tekton task", [
            ContentBlock.Paragraph("Runs a build step in a container."),
            ContentBlock.Code("apiVersion: tekton.dev/v1\nkind: Task\nspec:\n  steps:\n    - image: alpine", "yaml"),
        ]);

        // Web search syntax.
        await Add("phrase", "Pipeline syntax", [ContentBlock.Paragraph("The declarative pipeline syntax is the recommended way to write a Jenkinsfile.")]);
        await Add("apart", "Pipeline styles", [ContentBlock.Paragraph("A scripted pipeline is not declarative, and the two styles differ.")]);

        // Snippet safety: scraped markup must come back as text.
        await Add("markup", "Unsafe post", [ContentBlock.Paragraph("Someone pasted <script>alert('x')</script> and if (a < b && c) near the word quetzalcoatl.")]);

        // Site filter, removed pages, current version only.
        await Add("other-site", "Zephyrine elsewhere", [ContentBlock.Paragraph("On the versions test site.")], site: "testsite-versions");
        await Add("removed", "Zephyrine gone", [ContentBlock.Paragraph("This page will answer 404.")]);
        await data.RemoveAsync("testsite", Url("testsite", "removed"), T0.AddHours(1));
        await Add("versioned", "Release notes", [ContentBlock.Paragraph("Version one mentions the axolotl.")]);
        await Add("versioned", "Release notes", [ContentBlock.Paragraph("Version two mentions nothing special.")], minutes: 10);
    }

    public static string Url(string site, string key) => $"http://{site}:8080/search/{key}";

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }
        await Database.DisposeAsync();
    }
}

public sealed class SearchTests(SearchFixture fixture) : IClassFixture<SearchFixture>
{
    private HttpClient Viewer => (fixture.Factory ?? throw new InvalidOperationException("Not initialized.")).ClientAs(UserRole.Viewer);

    [PostgresFact]
    public async Task A_title_match_outranks_a_heading_match_which_outranks_a_body_match()
    {
        var hits = await SearchAsync("zephyrine&site=testsite");

        Assert.Equal(["in-title", "in-heading", "in-body"], hits.Items.Select(Key));
        Assert.True(hits.Items[0].Rank > hits.Items[1].Rank && hits.Items[1].Rank > hits.Items[2].Rank);
    }

    [PostgresTheory]
    [InlineData("withCredentials", "jenkinsfile")]
    [InlineData("usernamePassword", "jenkinsfile")]
    [InlineData("docker image", "jenkinsfile")]
    [InlineData("maven", "jenkinsfile")]
    [InlineData("tekton", "tekton-yaml")]
    [InlineData("alpine", "tekton-yaml")]
    public async Task Code_blocks_are_searchable(string query, string expected)
    {
        var hits = await SearchAsync(Uri.EscapeDataString(query));

        Assert.Equal([expected], hits.Items.Select(Key));
    }

    [PostgresTheory]
    [InlineData("\"declarative pipeline\"", new[] { "phrase" })]
    [InlineData("declarative pipeline", new[] { "phrase", "apart" })]
    [InlineData("declarative -scripted", new[] { "phrase" })]
    [InlineData("quetzalcoatl or axolotl", new[] { "markup" })]
    public async Task Web_search_syntax_works(string query, string[] expected)
    {
        var hits = await SearchAsync(Uri.EscapeDataString(query));

        Assert.Equal(expected.Order(StringComparer.Ordinal), hits.Items.Select(Key).Order(StringComparer.Ordinal));
        Assert.Equal(expected.Length, hits.Total);
    }

    [PostgresFact]
    public async Task Only_the_current_version_of_a_page_that_is_not_removed_is_searched()
    {
        Assert.Empty((await SearchAsync("axolotl")).Items);                   // only in version 1
        Assert.Single((await SearchAsync("special")).Items);                  // version 2
        Assert.DoesNotContain("removed", (await SearchAsync("zephyrine")).Items.Select(Key));
    }

    [PostgresFact]
    public async Task The_site_filter_limits_the_hits()
    {
        Assert.Equal(["other-site"], (await SearchAsync("zephyrine&site=testsite-versions")).Items.Select(Key));
        Assert.Equal(4, (await SearchAsync("zephyrine")).Total); // three on testsite plus the other site; the removed one is out
    }

    [PostgresFact]
    public async Task Snippets_mark_the_matches_and_keep_scraped_markup_as_text()
    {
        var hit = Assert.Single((await SearchAsync("quetzalcoatl")).Items);

        Assert.Contains("<mark>quetzalcoatl</mark>", hit.Snippet, StringComparison.Ordinal);
        // ts_headline's parser drops tag-shaped tokens (<script>, </script>) itself; any other markup character that
        // remains is HTML-encoded, so the only tags in a snippet are our <mark>s.
        Assert.DoesNotContain("<script", hit.Snippet, StringComparison.Ordinal);
        Assert.Contains("a &lt; b &amp;&amp; c", hit.Snippet, StringComparison.Ordinal);
        Assert.Equal(hit.Snippet.Split('<').Length - 1, 2 * (hit.Snippet.Split("<mark>").Length - 1));
        Assert.Equal(("Unsafe post", "testsite", "Page"), (hit.Title, hit.SiteId, hit.Kind));
    }

    [PostgresFact]
    public async Task A_stopword_only_query_finds_nothing_and_a_blank_one_is_a_400()
    {
        Assert.Equal(0, (await SearchAsync("the")).Total);

        var blank = await Viewer.GetAsync("/search?q=%20");
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Contains("\"q\"", await blank.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Pages_through_the_hits_in_rank_order()
    {
        var all = await SearchAsync("zephyrine");
        var first = await SearchAsync("zephyrine&pageSize=3&page=1");
        var second = await SearchAsync("zephyrine&pageSize=3&page=2");

        Assert.Equal(all.Items.Select(h => h.DocumentId), first.Items.Concat(second.Items).Select(h => h.DocumentId));
        Assert.Equal((4, 4, 1), (first.Total, second.Total, second.Items.Count));
    }

    [PostgresFact]
    public async Task The_search_predicate_can_use_the_gin_index()
    {
        // Few rows make a sequential scan cheaper, so the planner is told to avoid one; the plan must then use the index,
        // which proves the predicate is index-backed (a LIKE '%…%' could not be).
        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SET enable_seqscan = off;
            EXPLAIN SELECT v.id FROM document_versions v WHERE v.search_vector @@ websearch_to_tsquery('english', 'zephyrine');
            """, connection);
        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            plan.Add(reader.GetString(0));
        }

        Assert.Contains(plan, line => line.Contains("ix_document_versions_search_vector", StringComparison.Ordinal));
    }

    private async Task<PagedResponse<SearchHit>> SearchAsync(string query) =>
        (await Viewer.GetFromJsonAsync<PagedResponse<SearchHit>>($"/search?q={query}"))!;

    private string Key(SearchHit hit) => fixture.Ids.Single(kv => kv.Value == hit.DocumentId).Key;
}
