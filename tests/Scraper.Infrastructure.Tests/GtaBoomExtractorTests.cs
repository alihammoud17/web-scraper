using System.Globalization;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

public sealed class GtaBoomExtractorTests
{
    private static readonly NormalizedUrl AdderUrl = NormalizedUrl.Create("https://www.gtaboom.com/vehicles/adder-80bd");
    private static readonly NormalizedUrl AkulaUrl = NormalizedUrl.Create("https://www.gtaboom.com/vehicles/akula-6fa1");
    private readonly GtaBoomExtractor _extractor = new(new AngleSharpHtmlCleaner());

    [Fact]
    public void The_adder_page_gives_every_field()
    {
        var candidate = Extract("vehicle-adder.html", AdderUrl);
        var fields = Assert.IsType<GtaBoomFields>(candidate.SiteFields);

        Assert.Equal("Truffade Adder", candidate.Title);
        Assert.Equal("Truffade Adder", candidate.VehicleName);
        Assert.Equal(DocumentKind.Vehicle, candidate.Kind);
        Assert.Equal(
            new GtaBoomFields("Truffade", "Super", "Car", 1_000_000, 203.2m, new TimeSpan(0, 0, 1, 4, 365), 2, "AWD", "BASE GAME"),
            fields);
    }

    [Fact]
    public void A_helicopter_without_a_manufacturer_is_still_a_valid_document()
    {
        var candidate = Extract("vehicle-akula.html", AkulaUrl);

        Assert.Equal(
            new GtaBoomFields(null, "Helicopters", "Helicopter", 4_500_000, 253.1m, new TimeSpan(0, 0, 0, 54, 368), 4, "RWD", "THE DOOMSDAY HEIST"),
            candidate.SiteFields);
        Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch }));
    }

    [Fact]
    public void The_spec_lists_become_tables_in_page_order()
    {
        var blocks = Extract("vehicle-adder.html", AdderUrl).Blocks;
        var tables = blocks.OfType<TableBlock>().ToList();

        Assert.Contains("Heading1: Truffade Adder", blocks.Take(4).Select(Describe)); // after the release badge and class label, as on the page
        var specs = tables.Single(t => t.Caption == "Technical Specifications");
        Assert.Equal(["Spec", "Value"], specs.Header);
        Assert.Contains(["Manufacturer", "Truffade"], specs.Rows.Select(r => r.ToArray()));
        Assert.Contains(["Mass", "1,800 kg"], specs.Rows.Select(r => r.ToArray()));
        var performance = tables.Single(t => t.Caption == "Tested Performance");
        Assert.Contains(["Tested Lap Time", "1:04.365"], performance.Rows.Select(r => r.ToArray())); // the tooltip is not part of the label
        Assert.True(blocks.ToList().IndexOf(performance) < blocks.ToList().IndexOf(specs));
    }

    [Fact]
    public void Blocks_stop_before_the_tools_section_and_hold_no_images_or_comments()
    {
        var text = string.Join("\n", Extract("vehicle-adder.html", AdderUrl).Blocks.Select(Describe));

        Assert.DoesNotContain("Tools", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Compare this vehicle", text, StringComparison.Ordinal);
        Assert.DoesNotContain("media.gtaboom.com", text, StringComparison.Ordinal);
        Assert.DoesNotContain(".jpg", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("comment", text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("https://www.gtaboom.com/gta-v-vehicles-database-1fbe")]
    [InlineData("https://www.gtaboom.com/gta-v-vehicles-database-1fbe/page/2")]
    [InlineData("https://www.gtaboom.com/vehicles/racing-analytics")]
    public void Database_and_tool_pages_are_not_documents(string url)
    {
        Assert.IsType<ExtractionResult.NotADocument>(_extractor.Extract(FixtureFiles.Read("gtaboom", "database-page-1.html"), NormalizedUrl.Create(url)));
    }

    [Fact]
    public void A_page_without_main_content_fails_and_an_unreadable_lap_time_fails()
    {
        Assert.Equal("no main content element", Assert.IsType<ExtractionResult.Failed>(_extractor.Extract("<html><body></body></html>", AdderUrl)).Reason);

        var broken = FixtureFiles.Read("gtaboom", "vehicle-adder.html").Replace("1:04.365", "1m04s", StringComparison.Ordinal);
        Assert.StartsWith("unparseable lap time", Assert.IsType<ExtractionResult.Failed>(_extractor.Extract(broken, AdderUrl)).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_price_change_creates_a_new_content_hash()
    {
        var changed = FixtureFiles.Read("gtaboom", "vehicle-adder.html").Replace("$1,000,000", "$950,000", StringComparison.Ordinal);

        Assert.NotEqual(Hash(Extract("vehicle-adder.html", AdderUrl)), Hash(Candidate(_extractor.Extract(changed, AdderUrl))));
    }

    /// <summary>Static check: everything read from the page is in its raw HTTP response (no browser involved).</summary>
    [Theory]
    [InlineData("vehicle-adder.html", "https://www.gtaboom.com/vehicles/adder-80bd")]
    [InlineData("vehicle-akula.html", "https://www.gtaboom.com/vehicles/akula-6fa1")]
    public void Every_extracted_value_is_in_the_raw_response(string file, string url)
    {
        var raw = FixtureFiles.Read("gtaboom", file);
        var candidate = Extract(file, NormalizedUrl.Create(url));
        var fields = Assert.IsType<GtaBoomFields>(candidate.SiteFields);

        FixtureFiles.AssertInRawMarkup(raw, candidate.Title, "title");
        FixtureFiles.AssertInRawMarkup(raw, fields.Manufacturer, "manufacturer");
        FixtureFiles.AssertInRawMarkup(raw, fields.VehicleClass, "class");
        FixtureFiles.AssertInRawMarkup(raw, fields.VehicleType, "type");
        FixtureFiles.AssertInRawMarkup(raw, fields.PriceGtaDollars?.ToString("N0", CultureInfo.InvariantCulture), "price");
        FixtureFiles.AssertInRawMarkup(raw, fields.TopSpeedKmh?.ToString(CultureInfo.InvariantCulture) + " km/h", "top speed");
        FixtureFiles.AssertInRawMarkup(raw, fields.LapTime is { } lap ? $"{(int)lap.TotalMinutes}:{lap.Seconds:00}.{lap.Milliseconds:000}" : null, "lap time");
        FixtureFiles.AssertInRawMarkup(raw, $"{fields.Seats} seats", "seats");
        FixtureFiles.AssertInRawMarkup(raw, fields.DriveTrain, "drive train");
        FixtureFiles.AssertInRawMarkup(raw, fields.Release, "release");
        foreach (var table in candidate.Blocks.OfType<TableBlock>())
        {
            foreach (var cell in table.Rows.SelectMany(r => r))
            {
                FixtureFiles.AssertInRawMarkup(raw, cell, $"table cell ({table.Caption})");
            }
        }
    }

    private DocumentCandidate Extract(string file, NormalizedUrl url) => Candidate(_extractor.Extract(FixtureFiles.Read("gtaboom", file), url));

    private static DocumentCandidate Candidate(ExtractionResult result) => Assert.IsType<ExtractionResult.Extracted>(result).Candidate;

    private static ContentHash Hash(DocumentCandidate c) => new DocumentContent(c.Title!, c.VehicleName, c.PublishedAt, c.SiteFields!, c.Blocks).ComputeHash();

    private static string Describe(Block block) => block switch
    {
        ContentBlock { Kind: ContentBlockKind.Heading } h => $"Heading{h.HeadingLevel}: {h.Text}",
        ContentBlock { Kind: ContentBlockKind.List } l => $"List: {string.Join(" | ", l.ListItems!)}",
        ContentBlock c => $"{c.Kind}: {c.Text}",
        TableBlock t => $"Table({t.Caption}): {string.Join(" | ", t.Rows.Select(r => string.Join(" = ", r)))}",
        _ => block.GetType().Name,
    };
}
