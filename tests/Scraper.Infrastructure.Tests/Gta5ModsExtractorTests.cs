using System.Globalization;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

public sealed class Gta5ModsExtractorTests
{
    private static readonly NormalizedUrl OracleUrl = NormalizedUrl.Create("https://www.gta5-mods.com/vehicles/ubermacht-oracle-ii-xs-add-on-animated-legacy");
    private static readonly NormalizedUrl StanierUrl = NormalizedUrl.Create("https://www.gta5-mods.com/vehicles/vapid-stanier-remake");
    private readonly Gta5ModsExtractor _extractor = new(new AngleSharpHtmlCleaner());

    [Fact]
    public void The_oracle_mod_gives_its_facts_and_metrics()
    {
        var candidate = Extract("mod-oracle.html", OracleUrl);

        Assert.Equal("Übermacht Oracle II XS [Add-On | Animated | Legacy]", candidate.Title);
        Assert.Equal("Übermacht Oracle II XS", candidate.VehicleName);
        Assert.Equal(DocumentKind.Mod, candidate.Kind);
        Assert.Equal(DateTimeOffset.Parse("2026-11-22T11:37:22Z", CultureInfo.InvariantCulture), candidate.PublishedAt);
        var fields = Assert.IsType<Gta5ModsFields>(candidate.SiteFields);
        Assert.Equal("BD_One", fields.Author);
        Assert.Equal("2.0", fields.ModVersion);
        Assert.Equal(["Add-On", "Car", "Lore Friendly", "Vanilla Edit"], fields.Tags); // the mobile copy isn't counted twice
        Assert.Equal(candidate.PublishedAt, fields.UploadedAt);
        Assert.Equal(DateTimeOffset.Parse("2026-11-28T16:01:34Z", CultureInfo.InvariantCulture), fields.LastUpdatedAt);
        Assert.Equal(new ContentMetrics(969, 22, null), candidate.Metrics);
        Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch }));
    }

    [Fact]
    public void A_mod_without_the_add_on_tag_keeps_its_tags_and_has_no_replaces_field()
    {
        var candidate = Extract("mod-stanier-remake.html", StanierUrl);
        var fields = Assert.IsType<Gta5ModsFields>(candidate.SiteFields);

        Assert.Equal("Vapid Stanier Remake", candidate.VehicleName);
        Assert.Equal("XxxxA", fields.Author);
        Assert.Equal("0.92.1", fields.ModVersion);
        Assert.Equal(["Car", "Lore Friendly"], fields.Tags);
        Assert.Equal(new ContentMetrics(4415, 83, null), candidate.Metrics);
    }

    [Fact]
    public void The_only_blocks_are_the_description_paragraphs()
    {
        var blocks = Extract("mod-oracle.html", OracleUrl).Blocks;
        var text = string.Join("\n", blocks.OfType<ContentBlock>().Select(b => b.Text));

        Assert.All(blocks, b => Assert.Equal(ContentBlockKind.Paragraph, Assert.IsType<ContentBlock>(b).Kind));
        Assert.StartsWith("The Ubermacht Oracle II XS is for those who demand executive comfort", text, StringComparison.Ordinal);
        Assert.Contains("Because sometimes the standard Oracle just isn't enough.", text, StringComparison.Ordinal);
        Assert.Equal(1, blocks.OfType<ContentBlock>().Count(b => b.Text!.StartsWith("The Ubermacht", StringComparison.Ordinal))); // not repeated
        Assert.DoesNotContain("Show Full Description", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Download", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Scooby271", text, StringComparison.Ordinal); // a commenter's name
        Assert.DoesNotContain("img.gta5-mods.com", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_changed_download_count_does_not_create_a_version()
    {
        var before = Extract("mod-oracle.html", OracleUrl);
        var after = Extract("mod-oracle-counts-changed.html", OracleUrl);

        Assert.Equal(new ContentMetrics(1250, 30, null), after.Metrics);
        Assert.NotEqual(before.Metrics, after.Metrics);
        Assert.Equal(Hash(before), Hash(after));
    }

    [Fact]
    public void A_changed_description_creates_a_new_content_hash()
    {
        Assert.NotEqual(Hash(Extract("mod-oracle.html", OracleUrl)), Hash(Extract("mod-oracle-description-changed.html", OracleUrl)));
    }

    [Theory]
    [InlineData("https://www.gta5-mods.com/vehicles")]
    [InlineData("https://www.gta5-mods.com/vehicles/2")]
    [InlineData("https://www.gta5-mods.com/vehicles/884")]
    [InlineData("https://www.gta5-mods.com/vehicles/most-downloaded")]
    [InlineData("https://www.gta5-mods.com/vehicles/tags/car")]
    [InlineData("https://www.gta5-mods.com/vehicles/some-mod/download/123")]
    public void Listing_sort_tag_and_download_pages_are_not_documents(string url)
    {
        Assert.IsType<ExtractionResult.NotADocument>(_extractor.Extract(FixtureFiles.Read("gta5mods", "listing-page-1.html"), NormalizedUrl.Create(url)));
    }

    [Fact]
    public void A_mod_slug_with_an_underscore_is_a_document()
    {
        Assert.IsType<ExtractionResult.Extracted>(_extractor.Extract(
            FixtureFiles.Read("gta5mods", "mod-oracle.html"), NormalizedUrl.Create("https://www.gta5-mods.com/vehicles/gta-vi-grotti_vi")));
    }

    /// <summary>Static check: everything read from the page is in its raw HTTP response (no browser involved).</summary>
    [Theory]
    [InlineData("mod-oracle.html", "https://www.gta5-mods.com/vehicles/ubermacht-oracle-ii-xs-add-on-animated-legacy")]
    [InlineData("mod-stanier-remake.html", "https://www.gta5-mods.com/vehicles/vapid-stanier-remake")]
    public void Every_extracted_value_is_in_the_raw_response(string file, string url)
    {
        var raw = FixtureFiles.Read("gta5mods", file);
        var candidate = Extract(file, NormalizedUrl.Create(url));
        var fields = Assert.IsType<Gta5ModsFields>(candidate.SiteFields);

        FixtureFiles.AssertInRawMarkup(raw, candidate.Title, "title");
        FixtureFiles.AssertInRawMarkup(raw, fields.Author, "author");
        FixtureFiles.AssertInRawMarkup(raw, fields.ModVersion, "version");
        foreach (var tag in fields.Tags)
        {
            FixtureFiles.AssertInRawMarkup(raw, tag, "tag");
        }
        FixtureFiles.AssertInRawMarkup(raw, candidate.Metrics?.Downloads?.ToString("N0", CultureInfo.InvariantCulture), "downloads");
        FixtureFiles.AssertInRawMarkup(raw, candidate.Metrics?.Likes?.ToString("N0", CultureInfo.InvariantCulture), "likes");
        foreach (var paragraph in candidate.Blocks.OfType<ContentBlock>())
        {
            FixtureFiles.AssertInRawMarkup(raw, paragraph.Text, "description paragraph");
        }
        // The dates come from the page's JSON-LD block: plain data in the response, read without running anything.
        FixtureFiles.AssertInRawResponse(raw, $"\"datePublished\": \"{fields.UploadedAt:yyyy-MM-ddTHH:mm:ss}Z\"", "publish date");
        FixtureFiles.AssertInRawResponse(raw, $"\"dateModified\": \"{fields.LastUpdatedAt:yyyy-MM-ddTHH:mm:ss}Z\"", "update date");
    }

    private DocumentCandidate Extract(string file, NormalizedUrl url) =>
        Assert.IsType<ExtractionResult.Extracted>(_extractor.Extract(FixtureFiles.Read("gta5mods", file), url)).Candidate;

    private static ContentHash Hash(DocumentCandidate c) => new DocumentContent(c.Title!, c.VehicleName, c.PublishedAt, c.SiteFields!, c.Blocks).ComputeHash();
}
