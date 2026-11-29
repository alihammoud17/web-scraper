using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Scraper.Domain.Content;
using Scraper.Domain.Crawling;
using Scraper.Domain.Pages;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;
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
    [InlineData(typeof(DocumentVersion), new[] { nameof(DocumentVersion.DocumentId), nameof(DocumentVersion.VersionNumber) })]
    [InlineData(typeof(DocumentRejection), new[] { nameof(DocumentRejection.CrawlTaskId) })]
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
    [InlineData("gtaboom")]
    [InlineData("newswire")]
    [InlineData("gta5mods")]
    public void Real_sites_stay_polite(string siteId)
    {
        Assert.InRange(SeededRate(siteId), 0.01m, 1m);
    }

    [Fact]
    public void Gtaboom_replaces_gtacars_and_is_seeded_from_the_vehicles_database()
    {
        var gtaboom = SeededSite("gtaboom");
        var seeds = (IReadOnlyList<NormalizedUrl>)gtaboom[nameof(SiteConfig.SeedUrls)]!;

        Assert.Equal("https://www.gtaboom.com/gta-v-vehicles-database-1fbe", Assert.Single(seeds).Value);
        Assert.Equal(["/vehicles", "/gta-v-vehicles-database-1fbe"], (IReadOnlyList<string>)gtaboom[nameof(SiteConfig.AllowedPathPrefixes)]!);
        Assert.Equal(3, gtaboom[nameof(SiteConfig.MaxDepth)]);
        Assert.Equal(200, gtaboom[nameof(SiteConfig.MaxPages)]);
        Assert.Equal(1, SeededSite("gta5mods")[nameof(SiteConfig.MaxDepth)]); // until P8's pagination-aware depth
        Assert.DoesNotContain(
            _context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SiteConfig))!.GetSeedData(),
            row => (string)row[nameof(SiteConfig.Id)]! == "gtacars");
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

    public static TheoryData<SiteFields> SiteFieldsSamples() =>
    [
        new GtaBoomFields("Truffade", "Super", "Car", 1_000_000, 203.2m, new TimeSpan(0, 0, 1, 4, 365), 2, "AWD", "BASE GAME"),
        new NewswireFields("GTA Online", ["Bonuses", "Podium"]),
        new Gta5ModsFields("someauthor", "1.2", ["Car", "Add-On"], DateTimeOffset.UnixEpoch, null),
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
