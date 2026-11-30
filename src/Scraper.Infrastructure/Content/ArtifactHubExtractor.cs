using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Content;

/// <summary>
/// Artifact Hub package pages, read from the <b>rendered</b> DOM (the server sends an empty app shell; the worker renders
/// it with Playwright). Documents are Tekton tasks, Tekton pipelines and Argo templates:
/// <c>/packages/{tekton-task|tekton-pipeline|argo-template}/{repository}/{name}</c>.
/// <list type="bullet">
/// <item>Name, version, publisher and repository come from the page title, which the app sets to
/// <c>"{name} {version} · {publisher}/{repository}"</c>; the kind comes from the URL; the licence from the details' "License"
/// entry (often absent).</item>
/// <item>Blocks: the package description, then the README only (headings, paragraphs, lists, code, and the parameter
/// tables some publishers write). The views chart, last-year activity, security report, subscriptions and related
/// packages are never read: they change all the time and aren't content (ADR 0009).</item>
/// <item>Stars are a metric (outside the hash), read from the badge next to the "Star package" button.</item>
/// </list>
/// Search pages give no document (their package links are followed instead); the app's "not found" view is a failure.
/// Package READMEs belong to their publishers: cite the package page and publisher (docs/compliance/sites.md).
/// </summary>
public sealed partial class ArtifactHubExtractor(AngleSharpHtmlCleaner cleaner) : IContentExtractor
{
    private static readonly HtmlParser Parser = new();

    public string SiteId => ArtifactHubPackageFields.SiteKey;

    public ExtractionResult Extract(string html, NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(url);
        var path = PackagePath().Match(url.Path);
        if (!path.Success)
        {
            return new ExtractionResult.NotADocument(); // search pages and anything else under /packages
        }

        using var document = Parser.ParseDocument(html);
        if (document.QuerySelector("[class*='noDataWrapper']") is not null && document.QuerySelector("[data-testid='readme']") is null)
        {
            return new ExtractionResult.Failed("package not found (the app's not-found view)");
        }
        var title = PageTitle().Match(document.Title?.Trim() ?? string.Empty);
        if (!title.Success)
        {
            return new ExtractionResult.Failed("no package title (expected \"name version · publisher/repository\")");
        }
        var readme = document.QuerySelector("[data-testid='readme']");
        if (readme is null)
        {
            // Some packages have none; the app says "This package version does not provide a README file".
            return new ExtractionResult.Failed(html.Contains("does not provide a README file", StringComparison.Ordinal)
                ? "no README (the publisher provides none)"
                : "no README element");
        }

        var displayName = document.QuerySelector("[data-testid='mainPackage'] .h3") is { } heading
            ? AngleSharpHtmlCleaner.TextOf(heading)
            : string.Empty;
        var fields = new ArtifactHubPackageFields(
            Kind: path.Groups["kind"].Value,
            Repository: title.Groups["repository"].Value,
            Version: title.Groups["version"].Value,
            Publisher: title.Groups["publisher"].Value,
            License: License(document));

        var blocks = new List<Block>();
        if (document.QuerySelector("p[class*='_description']") is { } description && AngleSharpHtmlCleaner.TextOf(description) is { Length: > 0 } summary)
        {
            blocks.Add(ContentBlock.Paragraph(summary));
        }
        blocks.AddRange(cleaner.ToBlocks(Prepare(readme)));
        var plugins = readme.QuerySelectorAll("a[href]")
            .Select(a => PluginLink().Match(a.GetAttribute("href")!))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ExtractionResult.Extracted(new DocumentCandidate(
            SiteId, url, DocumentKind.Package, displayName.Length > 0 ? displayName : title.Groups["name"].Value, PublishedAt: null, fields,
            blocks, Metrics: new ContentMetrics(Stars: Stars(document)), PluginIds: plugins));
    }

    /// <summary>
    /// A copy of the README where the app's in-page links are plain text. Artifact Hub renders links to a README heading as
    /// <c>&lt;button&gt;</c>s ("see <i>Using basic-auth Credentials</i> below"); the cleaner drops buttons as page chrome,
    /// which would cut those words out of the sentence.
    /// </summary>
    private static IElement Prepare(IElement readme)
    {
        var copy = (IElement)readme.Clone(deep: true);
        foreach (var button in copy.QuerySelectorAll("button").ToList())
        {
            button.Replace(copy.Owner!.CreateTextNode(button.TextContent));
        }
        return copy;
    }

    /// <summary>The details' "License" entry: a small title followed by the SPDX id (e.g. <c>Apache-2.0</c>); null when the publisher gave none.</summary>
    private static string? License(IDocument document)
    {
        var label = document.QuerySelectorAll("[data-testid='smallTitle']")
            .FirstOrDefault(t => AngleSharpHtmlCleaner.TextOf(t).Equals("License", StringComparison.OrdinalIgnoreCase));
        var value = label?.NextElementSibling;
        if (value is null)
        {
            return null;
        }
        var text = AngleSharpHtmlCleaner.TextOf(value.QuerySelector(".visually-hidden") ?? value);
        return text.Length > 0 ? text : null;
    }

    /// <summary>The count badge next to the "Star package" button (the closest ancestor with a <c>span.badge</c> child).</summary>
    private static long? Stars(IDocument document)
    {
        for (var element = document.QuerySelector("button[aria-label='Star package']")?.ParentElement; element is not null; element = element.ParentElement)
        {
            if (element.Children.FirstOrDefault(c => c.LocalName == "span" && c.ClassList.Contains("badge")) is { } badge)
            {
                return long.TryParse(AngleSharpHtmlCleaner.TextOf(badge), NumberStyles.Integer, CultureInfo.InvariantCulture, out var stars) ? stars : null;
            }
        }
        return null;
    }

    [GeneratedRegex("^/packages/(?<kind>tekton-task|tekton-pipeline|argo-template)/(?<repository>[^/]+)/(?<name>[^/]+)$")]
    private static partial Regex PackagePath();

    [GeneratedRegex(@"^(?<name>\S+) (?<version>\S+) · (?<publisher>[^/\s]+)/(?<repository>\S+)$")]
    private static partial Regex PageTitle();

    [GeneratedRegex(@"^https?://plugins\.jenkins\.io/([A-Za-z0-9._-]+)/?$")]
    private static partial Regex PluginLink();
}
