using System.Net;
using System.Net.Http.Json;
using Scraper.Application.Ai;
using Scraper.Contracts;
using Scraper.Domain.Content;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>
/// Documents written through the real store (which chunks them) and embedded with chosen vectors, once for all tests. The
/// question's vector is <see cref="Question"/>: a chunk embedded with it is at distance 0.
/// </summary>
public sealed class HybridSearchFixture : IAsyncLifetime
{
    public const string Model = "nomic-embed-text";
    public const int Dimensions = 768;

    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    public static readonly float[] Question = Axis(0);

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
        async Task<Guid> Add(string key, string text, string site = "testsite", int minutes = 0) =>
            Ids[key] = await data.DocumentAsync(site, Url(site, key), $"Notes {key}", [ContentBlock.Paragraph(text)], T0.AddMinutes(minutes));

        // Found by both rankings, by meaning only, by keyword only.
        await data.EmbedAsync(await Add("both", "The quokka pipeline runs on every agent."), Model, Question);
        await data.EmbedAsync(await Add("meaning", "A marsupial that smiles at build agents."), Model, Mix(0, 1));
        await Add("keyword", "Quokka mentioned once, never embedded.");

        // Never returned with site=testsite: another site, an old version, a removed page, another model's vector.
        await data.EmbedAsync(await Add("other-site", "The quokka on the versions site.", site: "testsite-versions"), Model, Question);
        await data.EmbedAsync(await Add("versioned", "The quokka in version one."), Model, Question);
        await Add("versioned", "Version two talks about kangaroos instead.", minutes: 1);
        await data.EmbedAsync(await Add("removed", "A quokka on a page that is gone."), Model, Question);
        await data.RemoveAsync("testsite", Url("testsite", "removed"), T0.AddMinutes(2));
        await data.EmbedAsync(await Add("other-model", "Wombats burrow under the controller."), "another-model", Question);
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }
        await Database.DisposeAsync();
    }

    public static string Url(string site, string key) => $"http://{site}:8080/editable/hybrid-{key}";

    private static float[] Axis(int i)
    {
        var vector = new float[Dimensions];
        vector[i] = 1;
        return vector;
    }

    /// <summary>Halfway between two axes: cosine distance 1 - 1/√2 ≈ 0.29 to either.</summary>
    private static float[] Mix(int i, int j)
    {
        var vector = new float[Dimensions];
        vector[i] = vector[j] = 1;
        return vector;
    }
}

public sealed class HybridSearchTests(HybridSearchFixture fixture) : IClassFixture<HybridSearchFixture>
{
    private ApiFactory Factory => fixture.Factory ?? throw new InvalidOperationException("Not initialized.");

    [PostgresFact]
    public async Task Fuses_both_rankings_over_the_sites_current_chunks()
    {
        var result = await SearchAsync("/search/hybrid?q=quokka&site=testsite", reply: true);

        Assert.False(result.Degraded);
        Assert.Equal(["both", "keyword", "meaning"], result.Hits.Select(Key).Order(StringComparer.Ordinal));
        var both = result.Hits[0];
        Assert.Equal("both", Key(both));
        Assert.Equal(fixture.Ids["both"], both.DocumentId);
        Assert.Equal(("testsite", HybridSearchFixture.Url("testsite", "both"), "Notes both"), (both.SiteId, both.Url, both.Title));
        Assert.True(both.KeywordRank > 0);
        Assert.Equal(0, both.VectorDistance!.Value, precision: 5);
        Assert.Contains("<mark>quokka</mark>", both.Snippet, StringComparison.Ordinal);
        Assert.Equal(1.0 / 61 + 1.0 / 61, both.Score, precision: 12); // first in both lists

        var meaning = Assert.Single(result.Hits, h => Key(h) == "meaning");
        Assert.Null(meaning.KeywordRank); // no word of the question in it
        Assert.Equal(1 - 1 / Math.Sqrt(2), meaning.VectorDistance!.Value, precision: 5);
        var keyword = Assert.Single(result.Hits, h => Key(h) == "keyword");
        Assert.Null(keyword.VectorDistance); // never embedded
        Assert.True(keyword.KeywordRank > 0);
    }

    [PostgresFact]
    public async Task Without_a_site_other_sites_are_searched_too()
    {
        var result = await SearchAsync("/search/hybrid?q=quokka", reply: true);

        Assert.Contains(result.Hits, h => Key(h) == "other-site");
        Assert.Contains(result.Hits, h => Key(h) == "both");
    }

    [PostgresFact]
    public async Task Old_versions_removed_pages_and_other_models_are_never_returned()
    {
        var result = await SearchAsync("/search/hybrid?q=quokka kangaroos wombats&site=testsite", reply: true);

        var versioned = Assert.Single(result.Hits, h => Key(h) == "versioned");
        Assert.Contains("kangaroos", versioned.Snippet, StringComparison.Ordinal); // version two's chunk, not version one's
        Assert.Null(versioned.VectorDistance); // version two was never embedded
        Assert.DoesNotContain(result.Hits, h => Key(h) == "removed");
        var otherModel = Assert.Single(result.Hits, h => Key(h) == "other-model");
        Assert.Null(otherModel.VectorDistance); // found by its word only: its vector belongs to another model
    }

    [PostgresFact]
    public async Task Without_a_reply_the_hits_are_keyword_only_and_marked_degraded()
    {
        var result = await SearchAsync("/search/hybrid?q=quokka&site=testsite&top=20", reply: false);

        Assert.True(result.Degraded);
        Assert.Equal(["both", "keyword"], result.Hits.Select(Key).Order(StringComparer.Ordinal));
        Assert.All(result.Hits, h => Assert.Null(h.VectorDistance));
        Assert.Equal(1.0 / 61, result.Hits[0].Score, precision: 12);
    }

    [PostgresFact]
    public async Task Top_limits_the_hits()
    {
        var result = await SearchAsync("/search/hybrid?q=quokka&site=testsite&top=1", reply: true);

        Assert.Equal("both", Key(Assert.Single(result.Hits)));
    }

    [PostgresFact]
    public async Task The_sentence_window_chunker_searches_its_own_chunks()
    {
        var structure = await SearchAsync("/search/hybrid?q=quokka&site=testsite", reply: true);
        var windows = await SearchAsync("/search/hybrid?q=quokka&site=testsite&chunker=sentencewindow", reply: true);

        // The same documents (one short paragraph each: the window holds the same text, so the same cached vector), but
        // other chunks: the sentence-window rows.
        Assert.Equal(structure.Hits.Select(Key).Order(StringComparer.Ordinal), windows.Hits.Select(Key).Order(StringComparer.Ordinal));
        Assert.Empty(windows.Hits.Select(h => h.ChunkId).Intersect(structure.Hits.Select(h => h.ChunkId)));
        await using var db = fixture.Database.CreateContext();
        var chunkers = windows.Hits.Select(h => db.Chunks.Single(c => c.Id == h.ChunkId).Chunker).Distinct();
        Assert.Equal([ChunkerKind.SentenceWindow], chunkers);
    }

    [PostgresTheory]
    [InlineData("/search/hybrid?q=quokka&chunker=Paragraph", "chunker")]
    [InlineData("/search/hybrid?q=quokka&chunker=1", "chunker")]
    [InlineData("/search/hybrid", "q")]
    [InlineData("/search/hybrid?q=%20", "q")]
    [InlineData("/search/hybrid?q=quokka&top=0", "top")]
    [InlineData("/search/hybrid?q=quokka&top=21", "top")]
    public async Task Bad_parameters_are_validation_problems(string path, string field)
    {
        var response = await Factory.ClientAs(UserRole.Viewer).GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private async Task<HybridSearchResponse> SearchAsync(string path, bool reply)
    {
        Factory.Embedder.Reply = reply ? new QueryEmbedding(HybridSearchFixture.Model, HybridSearchFixture.Question) : null;
        var result = await Factory.ClientAs(UserRole.Viewer).GetFromJsonAsync<HybridSearchResponse>(path);
        return result ?? throw new InvalidOperationException("Empty response.");
    }

    private string Key(HybridSearchHit hit) => fixture.Ids.Single(pair => pair.Value == hit.DocumentId).Key;
}
