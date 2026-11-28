using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Content;

/// <summary>
/// The local TestSite's editable pages (<c>/editable/{id}</c>) as documents, so versioning, 304s and removed pages can be
/// demonstrated end to end without a live site. Every other TestSite page is not a document. One instance per local test
/// site (<c>testsite</c> and the <c>testsite-versions</c> alias).
/// </summary>
public sealed partial class TestSiteExtractor(AngleSharpHtmlCleaner cleaner, string siteId) : IContentExtractor
{
    private static readonly HtmlParser Parser = new();

    public string SiteId { get; } = TestSiteFields.IsLocalTestSite(siteId)
        ? siteId
        : throw new ArgumentException($"'{siteId}' is not a local test site.", nameof(siteId));

    public ExtractionResult Extract(string html, NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(url);
        if (!EditablePage().IsMatch(url.Path))
        {
            return new ExtractionResult.NotADocument();
        }

        using var document = Parser.ParseDocument(html);
        var title = document.QuerySelector("h1") is { } heading ? AngleSharpHtmlCleaner.TextOf(heading) : null;
        return new ExtractionResult.Extracted(new DocumentCandidate(
            SiteId, url, DocumentKind.Page, title, VehicleName: null, PublishedAt: null, new TestSiteFields(),
            document.Body is { } body ? cleaner.ToBlocks(body) : []));
    }

    [GeneratedRegex(@"^/editable/[A-Za-z0-9_-]+$")]
    private static partial Regex EditablePage();
}
