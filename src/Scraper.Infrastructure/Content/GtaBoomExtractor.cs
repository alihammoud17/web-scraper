using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Content;

/// <summary>
/// GTA BOOM vehicle pages (<c>/vehicles/&lt;name&gt;-&lt;4 hex&gt;</c>), read from the server-rendered HTML. Selectors anchor
/// on the heading id and on visible labels ("Manufacturer", "Online price", "Tested Lap Time"), never on the utility CSS
/// classes, which change with every redesign. The database and tool pages have no document. Blocks are the article content
/// inside <c>main</c>, cut before the "Tools" section; images and comments never reach a block (licence conditions in
/// docs/compliance/sites.md).
/// </summary>
public sealed partial class GtaBoomExtractor(AngleSharpHtmlCleaner cleaner) : IContentExtractor
{
    private static readonly HtmlParser Parser = new();

    /// <summary>Values GTA BOOM shows when a field doesn't apply ("Manufacturer: -" on most aircraft).</summary>
    private static readonly HashSet<string> NoValue = new(StringComparer.OrdinalIgnoreCase) { "", "-", "–", "—", "N/A", "n/a", "Untested", "TBD" };

    public string SiteId => GtaBoomFields.SiteKey;

    public ExtractionResult Extract(string html, NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(url);
        if (!VehiclePage().IsMatch(url.Path))
        {
            return new ExtractionResult.NotADocument();
        }

        using var document = Parser.ParseDocument(html);
        var main = document.QuerySelector("main#primary-content") ?? document.QuerySelector("main");
        if (main is null)
        {
            return new ExtractionResult.Failed("no main content element");
        }

        var name = Value(AngleSharpHtmlCleaner.Clean(document.QuerySelector("h1#vehicle-detail-heading")?.TextContent));
        var specs = Specs(main);

        if (!TryParseLapTime(Spec(specs, "Tested Lap Time"), out var lapTime))
        {
            return new ExtractionResult.Failed($"unparseable lap time '{Spec(specs, "Tested Lap Time")}'");
        }

        var fields = new GtaBoomFields(
            Manufacturer: Spec(specs, "Manufacturer"),
            VehicleClass: Spec(specs, "Vehicle Class"),
            VehicleType: Spec(specs, "Vehicle Type"),
            PriceGtaDollars: Digits(OnlinePrice(main)),
            TopSpeedKmh: TopSpeedKmh(Spec(specs, "Tested Top Speed")),
            LapTime: lapTime,
            Seats: (int?)Digits(Spec(specs, "Seats")),
            DriveTrain: Spec(specs, "Drive Train"),
            Release: Release(main));

        return new ExtractionResult.Extracted(new DocumentCandidate(
            SiteId, url, DocumentKind.Vehicle, name, name, PublishedAt: null, fields, cleaner.ToBlocks(ContentBeforeTools(main))));
    }

    /// <summary>Every dt/dd pair on the page, by label (the first one wins). Tooltips inside a label are ignored.</summary>
    private static Dictionary<string, string> Specs(IElement main)
    {
        var specs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var term in main.QuerySelectorAll("dt"))
        {
            var label = (IElement)term.Clone(deep: true);
            foreach (var noise in label.QuerySelectorAll("[role=tooltip], button, svg").ToList())
            {
                noise.Remove();
            }
            var key = AngleSharpHtmlCleaner.Clean(label.TextContent);
            if (key.Length > 0 && term.NextElementSibling is { LocalName: "dd" } value)
            {
                specs.TryAdd(key, AngleSharpHtmlCleaner.Clean(value.TextContent));
            }
        }
        return specs;
    }

    private static string? Spec(Dictionary<string, string> specs, string label) => specs.TryGetValue(label, out var value) ? Value(value) : null;

    private static string? Value(string? text) => text is null || NoValue.Contains(text.Trim()) ? null : text.Trim();

    /// <summary>The big number in the header card: the paragraph right before the one that says "Online price".</summary>
    private static string? OnlinePrice(IElement main) =>
        main.QuerySelectorAll("p")
            .FirstOrDefault(p => AngleSharpHtmlCleaner.Clean(p.TextContent).Equals("Online price", StringComparison.OrdinalIgnoreCase))
            ?.PreviousElementSibling?.TextContent is { } price ? Value(AngleSharpHtmlCleaner.Clean(price)) : null;

    /// <summary>The "★ BASE GAME" / "★ THE DOOMSDAY HEIST" badge on the preview image.</summary>
    private static string? Release(IElement main) =>
        main.QuerySelectorAll("span")
            .Select(s => AngleSharpHtmlCleaner.Clean(s.TextContent))
            .FirstOrDefault(t => t.StartsWith('★')) is { } badge ? Value(badge.TrimStart('★').Trim()) : null;

    /// <summary>"126.3 mph / 203.2 km/h" → 203.2.</summary>
    private static decimal? TopSpeedKmh(string? text) =>
        text is not null && KilometresPerHour().Match(text) is { Success: true } match
            ? decimal.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
            : null;

    /// <summary>"1:04.365" → 1 min 4.365 s. Missing is fine (untested vehicles); present but unreadable is a failure.</summary>
    private static bool TryParseLapTime(string? text, out TimeSpan? lapTime)
    {
        lapTime = null;
        if (text is null)
        {
            return true;
        }
        var match = LapTimePattern().Match(text);
        if (!match.Success)
        {
            return false;
        }
        var fraction = match.Groups[3].Value.PadRight(3, '0');
        lapTime = new TimeSpan(0, 0, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(fraction, CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>"$1,000,000" → 1000000; "2 seats" → 2; null when there are no digits.</summary>
    private static long? Digits(string? text)
    {
        if (text is null)
        {
            return null;
        }
        var match = LeadingNumber().Match(text);
        return match.Success && long.TryParse(match.Value.Replace(",", "", StringComparison.Ordinal), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    /// <summary>A copy of main without the "Tools" section and everything after it (tool widgets, comparisons).</summary>
    private static IElement ContentBeforeTools(IElement main)
    {
        var copy = (IElement)main.Clone(deep: true);
        var tools = copy.QuerySelectorAll("h2").FirstOrDefault(h => AngleSharpHtmlCleaner.Clean(h.TextContent) == "Tools");
        if (tools is null)
        {
            return copy;
        }
        // Remove the heading's section and every later sibling, at each level up to main.
        var node = tools.ParentElement ?? tools;
        while (node is not null && node != copy)
        {
            while (node.NextElementSibling is { } later)
            {
                later.Remove();
            }
            var parent = node.ParentElement;
            if (node == (tools.ParentElement ?? tools))
            {
                node.Remove();
            }
            node = parent;
        }
        return copy;
    }

    [GeneratedRegex(@"^/vehicles/[a-z0-9-]+-[0-9a-f]{4}$")]
    private static partial Regex VehiclePage();

    [GeneratedRegex(@"([\d.]+)\s*km/h", RegexOptions.IgnoreCase)]
    private static partial Regex KilometresPerHour();

    [GeneratedRegex(@"^(\d+):(\d{2})\.(\d{1,3})$")]
    private static partial Regex LapTimePattern();

    [GeneratedRegex(@"\d[\d,]*")]
    private static partial Regex LeadingNumber();
}
