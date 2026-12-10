using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Pages;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Infrastructure.Tests;

/// <summary>Checks the EF model and migrations without a database (building the model never connects).</summary>
public sealed class ModelTests : IDisposable
{
    private readonly ScraperDbContext _context = new ScraperDbContextFactory().CreateDbContext([]);

    [Fact]
    public void Migrations_match_the_model()
    {
        Assert.False(
            _context.Database.HasPendingModelChanges(),
            "The model changed without a migration. Run 'dotnet ef migrations add <Name>' (see CLAUDE.md).");
    }

    // The natural keys that make every write an idempotent upsert (see docs/plans, P3).
    [Theory]
    [InlineData(typeof(Page), new[] { nameof(Page.SiteId), nameof(Page.Url) })]
    [InlineData(typeof(CrawlTask), new[] { nameof(CrawlTask.CrawlJobId), nameof(CrawlTask.Url) })]
    [InlineData(typeof(PageFetch), new[] { nameof(PageFetch.CrawlTaskId) })]
    [InlineData(typeof(Link), new[] { nameof(Link.SourcePageId), nameof(Link.TargetUrl) })]
    [InlineData(typeof(Document), new[] { nameof(Document.PageId) })]
    [InlineData(typeof(DocumentVersion), new[] { nameof(DocumentVersion.DocumentId), nameof(DocumentVersion.ContentHash) })]
    [InlineData(typeof(Block), new[] { "DocumentVersionId", nameof(Block.Ordinal) })]
    [InlineData(typeof(MetricsSnapshot), new[] { nameof(MetricsSnapshot.CrawlTaskId) })]
    [InlineData(typeof(DeadLetterEntry), new[] { nameof(DeadLetterEntry.CrawlTaskId) })]
    [InlineData(typeof(DeadLetterEntry), new[] { nameof(DeadLetterEntry.DocumentVersionId) })]
    [InlineData(typeof(DocumentVersion), new[] { nameof(DocumentVersion.DocumentId), nameof(DocumentVersion.VersionNumber) })]
    [InlineData(typeof(DocumentRejection), new[] { nameof(DocumentRejection.CrawlTaskId) })]
    [InlineData(typeof(User), new[] { nameof(User.Username) })]
    public void Natural_keys_have_unique_indexes(Type entity, string[] properties)
    {
        var entityType = _context.Model.FindEntityType(entity);
        Assert.NotNull(entityType);

        var index = entityType.GetIndexes()
            .SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual(properties));

        Assert.NotNull(index);
        Assert.True(index.IsUnique, $"Index on {entity.Name}({string.Join(", ", properties)}) must be unique.");
    }

    [Fact]
    public void The_search_vector_has_a_gin_index()
    {
        var version = _context.Model.FindEntityType(typeof(DocumentVersion))!;
        var index = version.GetIndexes().Single(i => i.Properties.Select(p => p.Name).SequenceEqual(["SearchVector"]));

        Assert.Equal("gin", index.FindAnnotation("Npgsql:IndexMethod")?.Value);
        Assert.Equal("search_vector", version.FindProperty("SearchVector")!.GetColumnName());
    }

    [Fact]
    public void No_foreign_key_cascades_deletes()
    {
        // Pages and content are never deleted (marked removed instead); RESTRICT makes an accidental delete fail.
        var offenders = _context.Model.GetEntityTypes()
            .SelectMany(e => e.GetDeclaredForeignKeys())
            .Where(fk => fk.DeleteBehavior != DeleteBehavior.Restrict)
            .Select(fk => $"{fk.DeclaringEntityType.ClrType.Name} → {fk.PrincipalEntityType.ClrType.Name}")
            .ToList();

        Assert.True(offenders.Count == 0, "Foreign keys without Restrict: " + string.Join(", ", offenders));
    }

    // The typo guard for real sites: RateLimit's ceiling (200 req/s) exists for the local benchmark site, so the
    // politeness of the three public sites is checked here, on the migration's seed data.
    [Theory]
    [InlineData("jenkins-io")]
    [InlineData("jenkins-community")]
    [InlineData("artifacthub")]
    public void Real_sites_stay_polite(string siteId)
    {
        Assert.InRange(SeededRate(siteId), 0.01m, 1m);
    }

    [Fact]
    public void The_jenkins_sites_replace_the_old_theme_with_their_scopes_and_exclusions()
    {
        var docs = SeededSite("jenkins-io");
        var forum = SeededSite("jenkins-community");
        var hub = SeededSite("artifacthub");

        Assert.Equal(["/doc", "/blog"], (IReadOnlyList<string>)docs[nameof(SiteConfig.AllowedPathPrefixes)]!);
        Assert.Equal(["/t", "/latest", "/c"], (IReadOnlyList<string>)forum[nameof(SiteConfig.AllowedPathPrefixes)]!);
        Assert.Equal(["/u/", "/t/*.md$", "/t/*.rss$", "/t/*/print"], (IReadOnlyList<string>)forum[nameof(SiteConfig.ExcludedPathPatterns)]!);
        Assert.Equal(["/latest", "/c/"], (IReadOnlyList<string>)forum[nameof(SiteConfig.PaginationPathPatterns)]!);
        Assert.Empty((IReadOnlyList<string>)docs[nameof(SiteConfig.PaginationPathPatterns)]!);
        // Budgets sized for P9's targets: the forum reaches 500+ pages, jenkins.io 100+ documents.
        Assert.Equal((1, 600), ((int)forum[nameof(SiteConfig.MaxDepth)]!, (int)forum[nameof(SiteConfig.MaxPages)]!));
        Assert.Equal((2, 300), ((int)docs[nameof(SiteConfig.MaxDepth)]!, (int)docs[nameof(SiteConfig.MaxPages)]!));
        Assert.Equal(FetchMode.Browser, hub[nameof(SiteConfig.FetchMode)]);
        Assert.Equal(["/packages/search", "/packages/tekton-task", "/packages/tekton-pipeline", "/packages/argo-template"],
            (IReadOnlyList<string>)hub[nameof(SiteConfig.AllowedPathPrefixes)]!);
        var hubSeeds = (IReadOnlyList<NormalizedUrl>)hub[nameof(SiteConfig.SeedUrls)]!;
        Assert.Equal(7, hubSeeds.Count); // search pages 1-7: 140 packages for the 100+ documents
        Assert.Contains("&page=7&", hubSeeds[^1].Value, StringComparison.Ordinal); // the query is normalized (sorted)
        Assert.Equal((1, 160), ((int)hub[nameof(SiteConfig.MaxDepth)]!, (int)hub[nameof(SiteConfig.MaxPages)]!));
        Assert.Equal((1m, 0.5m, 0.2m), (SeededRate("jenkins-io"), SeededRate("jenkins-community"), SeededRate("artifacthub")));
        string[] seeded = [.. _context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SiteConfig))!.GetSeedData()
            .Select(row => (string)row[nameof(SiteConfig.Id)]!).Order()];
        Assert.Equal(["artifacthub", "jenkins-community", "jenkins-io", "testsite", "testsite-bench", "testsite-browser", "testsite-versions"], seeded);
        // Browser sites wait for a selector, never for network idle; HTTP sites have none.
        Assert.Contains("[data-testid='readme']", (string)hub[nameof(SiteConfig.RenderReadySelector)]!, StringComparison.Ordinal);
        Assert.Null(docs[nameof(SiteConfig.RenderReadySelector)]);
    }

    [Fact]
    public void Test_site_profiles_are_seeded_on_separate_hosts()
    {
        Assert.Equal(5m, SeededRate("testsite"));
        Assert.Equal(200m, SeededRate("testsite-bench"));
        Assert.Equal("testsite-bench:8080", ((NormalizedUrl)SeededSite("testsite-bench")[nameof(SiteConfig.BaseUrl)]!).Authority);
        var versions = SeededSite("testsite-versions");
        Assert.Equal("testsite-versions:8080", ((NormalizedUrl)versions[nameof(SiteConfig.BaseUrl)]!).Authority);
        Assert.Equal(["/editable"], (IReadOnlyList<string>)versions[nameof(SiteConfig.AllowedPathPrefixes)]!);
        Assert.Equal(0, versions[nameof(SiteConfig.MaxDepth)]); // editable pages are re-checked, never expanded
        var browser = SeededSite("testsite-browser");
        Assert.Equal("testsite-browser:8080", ((NormalizedUrl)browser[nameof(SiteConfig.BaseUrl)]!).Authority);
        Assert.Equal(FetchMode.Browser, browser[nameof(SiteConfig.FetchMode)]);
        Assert.Equal("#links a", browser[nameof(SiteConfig.RenderReadySelector)]);
    }

    [Theory]
    [MemberData(nameof(SiteFieldsSamples))]
    public void Site_fields_round_trip_through_the_jsonb_converter(SiteFields fields)
    {
        var converter = SiteFieldsProperty().GetValueConverter();
        Assert.NotNull(converter);

        var json = (string)converter.ConvertToProvider(fields)!;
        var restored = (SiteFields)converter.ConvertFromProvider(json)!;

        Assert.Contains($"\"site\":\"{fields.Site}\"", json, StringComparison.Ordinal);
        Assert.Equal(fields.GetType(), restored.GetType());
        Assert.Equal(fields.CanonicalFields(), restored.CanonicalFields());
    }

    [Fact]
    public void Site_fields_are_read_when_the_discriminator_is_not_the_first_key()
    {
        // The key order jsonb gives back for an Artifact Hub row: "kind" sorts before "site".
        const string json =
            """{"kind": "tekton-task", "site": "artifacthub", "license": null, "version": "0.1.0", "publisher": "red-hat", "repository": "tekton-catalog-tasks"}""";

        var restored = SiteFieldsProperty().GetValueConverter()!.ConvertFromProvider(json);

        Assert.Equal(new ArtifactHubPackageFields("tekton-task", "tekton-catalog-tasks", "0.1.0", "red-hat", null), restored);
    }

    public static TheoryData<SiteFields> SiteFieldsSamples() =>
    [
        new TestSiteFields(),
        new JenkinsDocFields("book", JenkinsPageKind.BlogPost, ["workflow-aggregator"], ["A. Author"]),
        new ForumTopicFields("Using Jenkins", ["question"], "doer.map8h", DateTimeOffset.UnixEpoch, 3),
        new ArtifactHubPackageFields("tekton-task", "tekton-catalog-tasks", "0.4", "Tekton", "Apache-2.0"),
    ];

    public void Dispose() => _context.Dispose();

    // Seed data (HasData) lives only in the design-time model, not in the read-optimized runtime model.
    private IDictionary<string, object?> SeededSite(string siteId) =>
        _context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SiteConfig))!.GetSeedData()
            .Single(row => (string)row[nameof(SiteConfig.Id)]! == siteId);

    private decimal SeededRate(string siteId) => ((RateLimit)SeededSite(siteId)[nameof(SiteConfig.RateLimit)]!).RequestsPerSecond;

    private IProperty SiteFieldsProperty() =>
        _context.Model.FindEntityType(typeof(DocumentVersion))!.FindProperty(nameof(DocumentVersion.SiteFields))!;
}
