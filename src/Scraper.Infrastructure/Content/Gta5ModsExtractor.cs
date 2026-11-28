using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Content;

/// <summary>
/// GTA5-Mods mod pages (<c>/vehicles/&lt;slug&gt;</c>), read from the server-rendered HTML. Factual fields come from the
/// page's JSON-LD <c>CreativeWork</c> (title, author, publish and update dates) where possible, plus the version, tags and
/// the download/like counters (a metrics snapshot, never hashed: ADR 0009). The only blocks are the mod description: the
/// author's text, stored with source URL and author credit (docs/compliance/sites.md). Comments, download buttons and the
/// version list never reach a block. Listing, sort and tag pages have no document. The site has no "replaces" field;
/// the tags (Add-On, Car, …) are kept as they are.
/// </summary>
public sealed partial class Gta5ModsExtractor(AngleSharpHtmlCleaner cleaner) : IContentExtractor
{
    private static readonly HtmlParser Parser = new();

    /// <summary>Second path segments that are listings, not mods (pagination is numeric).</summary>
    private static readonly HashSet<string> ListingSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        "tags", "latest-uploads", "most-downloaded", "most-liked", "highest-rated", "featured", "day", "week", "month",
    };

    public string SiteId => Gta5ModsFields.SiteKey;

    public ExtractionResult Extract(string html, NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(url);
        if (ModPage().Match(url.Path) is not { Success: true } match
            || ListingSegments.Contains(match.Groups[1].Value)
            || match.Groups[1].Value.All(char.IsAsciiDigit))
        {
            return new ExtractionResult.NotADocument();
        }

        using var document = Parser.ParseDocument(html);
        var json = CreativeWork(document);
        var heading = document.QuerySelectorAll("h1").FirstOrDefault(h => h.QuerySelector("span.version") is not null);

        var title = Text(json, "name") ?? TitleFromHeading(heading);
        var version = heading?.QuerySelector("span.version") is { } v ? NonEmpty(AngleSharpHtmlCleaner.TextOf(v)) : null;
        var publishedAt = Date(json, "datePublished");
        var tags = document.QuerySelectorAll("#tag-list .label")
            .Select(AngleSharpHtmlCleaner.TextOf)
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal) // the tag list is repeated for the mobile layout
            .ToList();

        var fields = new Gta5ModsFields(Text(json, "author"), version, tags, publishedAt, Date(json, "dateModified"));
        var stats = document.QuerySelector(".file-stats");
        var metrics = new ContentMetrics(Count(stats?.QuerySelector(".num-downloads")), Count(stats?.QuerySelector(".num-likes")), Views: null);

        return new ExtractionResult.Extracted(new DocumentCandidate(
            SiteId, url, DocumentKind.Mod, title, VehicleName(title), publishedAt, fields, Description(document), metrics));
    }

    /// <summary>The first description body (the page repeats it for mobile) without its "Show Full Description" button.</summary>
    private IReadOnlyList<Block> Description(IDocument document)
    {
        if (document.QuerySelector(".file-description .description-body") is not { } body)
        {
            return [];
        }
        var copy = (IElement)body.Clone(deep: true);
        foreach (var button in copy.QuerySelectorAll(".read-more-button-container").ToList())
        {
            button.Remove();
        }
        return cleaner.ToBlocks(copy);
    }

    private static JsonElement? CreativeWork(IDocument document)
    {
        foreach (var script in document.QuerySelectorAll("script[type='application/ld+json']"))
        {
            try
            {
                using var json = JsonDocument.Parse(script.TextContent);
                if (json.RootElement.ValueKind == JsonValueKind.Object
                    && json.RootElement.TryGetProperty("@type", out var type) && type.GetString() == "CreativeWork")
                {
                    return json.RootElement.Clone();
                }
            }
            catch (JsonException)
            {
                // A malformed block is skipped; the heading fallback still gives the title.
            }
        }
        return null;
    }

    private static string? Text(JsonElement? json, string property) =>
        json is { } j && j.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? NonEmpty(AngleSharpHtmlCleaner.Clean(value.GetString()))
            : null;

    private static DateTimeOffset? Date(JsonElement? json, string property) =>
        Text(json, property) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToUniversalTime()
            : null;

    /// <summary>The h1 text without its version span: "Übermacht Oracle II XS [Add-On | Animated | Legacy]".</summary>
    private static string? TitleFromHeading(IElement? heading)
    {
        if (heading is null)
        {
            return null;
        }
        var copy = (IElement)heading.Clone(deep: true);
        copy.QuerySelector("span.version")?.Remove();
        return NonEmpty(AngleSharpHtmlCleaner.TextOf(copy));
    }

    /// <summary>
    /// A candidate Phase 2 join key: the title without bracketed groups ("[Add-On | Legacy]", "(Replace)"), e.g.
    /// "Übermacht Oracle II XS". Matching it to GTA BOOM's names is Phase 2's job.
    /// </summary>
    private static string? VehicleName(string? title) =>
        title is null ? null : NonEmpty(AngleSharpHtmlCleaner.Clean(BracketGroups().Replace(title, " ")).Trim(' ', '-', '|', ':'));

    private static long? Count(IElement? element) =>
        element is not null && long.TryParse(AngleSharpHtmlCleaner.TextOf(element).Replace(",", "", StringComparison.Ordinal),
            NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : null;

    private static string? NonEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    [GeneratedRegex(@"^/vehicles/([a-z0-9_-]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ModPage();

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)")]
    private static partial Regex BracketGroups();
}
