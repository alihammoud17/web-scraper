using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Content;

/// <summary>
/// jenkins.io pages, read from the server-rendered HTML (Asciidoctor output): documentation under <c>/doc/</c> (the root is
/// <c>div.col-lg-9</c>) and blog posts <c>/blog/YYYY/MM/DD/slug/</c> (the root is <c>div.blog-content</c>; authors and
/// date come from the byline). Before cleaning, two Asciidoctor layouts are rewritten so they don't become fake tables:
/// admonitions ("Note", "Tip", "Warning") become a label and their content, and code-callout tables become ordered lists.
/// Real data tables (<c>table.tableblock</c>) stay tables, and Jenkinsfile examples become code blocks. Plugin ids come
/// from links to plugins.jenkins.io (concepts for Phase 2). Content licence: CC BY-SA 4.0 (docs/compliance/sites.md).
/// </summary>
public sealed partial class JenkinsIoExtractor(AngleSharpHtmlCleaner cleaner) : IContentExtractor
{
    private static readonly HtmlParser Parser = new();

    public string SiteId => JenkinsDocFields.SiteKey;

    public ExtractionResult Extract(string html, NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(url);
        var isBlogPost = BlogPost().IsMatch(url.Path);
        if (!isBlogPost && !url.Path.StartsWith("/doc/", StringComparison.Ordinal))
        {
            return new ExtractionResult.NotADocument(); // the blog index, its pages, author pages
        }

        using var document = Parser.ParseDocument(html);
        var root = isBlogPost ? document.QuerySelector("div.blog-content") : document.QuerySelector("div.col-lg-9");
        if (root is null)
        {
            return new ExtractionResult.Failed(isBlogPost ? "no blog content element" : "no documentation content element");
        }

        var content = Prepare(root);
        var title = Title(document, content, isBlogPost);
        var kind = isBlogPost ? JenkinsPageKind.BlogPost
            : url.Path.StartsWith("/doc/pipeline/steps/", StringComparison.Ordinal) ? JenkinsPageKind.StepsReference
            : JenkinsPageKind.Documentation;
        var plugins = content.QuerySelectorAll("a[href]")
            .Select(a => PluginLink().Match(a.GetAttribute("href")!))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var byline = document.QuerySelector(".post-attrs");
        var authors = isBlogPost && byline is not null
            ? byline.QuerySelectorAll("a.app-author-link[data-user-name]").Select(a => a.GetAttribute("data-user-name")!.Trim()).Distinct().ToList()
            : [];
        var publishedAt = isBlogPost && byline is not null ? BylineDate(AngleSharpHtmlCleaner.TextOf(byline)) : null;

        var fields = new JenkinsDocFields(Section(url), kind, plugins, authors);
        return new ExtractionResult.Extracted(new DocumentCandidate(
            SiteId, url, isBlogPost ? DocumentKind.BlogPost : DocumentKind.Documentation, title, VehicleName: null, publishedAt, fields,
            cleaner.ToBlocks(content), PluginIds: plugins));
    }

    /// <summary>A copy of the content root without page navigation and table of contents, with admonitions and code callouts rewritten.</summary>
    private static IElement Prepare(IElement root)
    {
        var copy = (IElement)root.Clone(deep: true);
        foreach (var navigation in copy.QuerySelectorAll("a.doc-page-link").Select(a => a.Closest(".row") ?? a).Distinct().ToList())
        {
            navigation.Remove(); // the ⇐ previous / ⇑ up / next ⇒ links
        }
        foreach (var toc in copy.QuerySelectorAll("#toc, .toc").ToList())
        {
            toc.Remove(); // the in-page "Table of Contents": navigation, not content
        }

        foreach (var admonition in copy.QuerySelectorAll(".admonitionblock").ToList())
        {
            var label = admonition.ClassList.FirstOrDefault(c => c is "note" or "tip" or "important" or "warning" or "caution");
            var replacement = admonition.Owner!.CreateElement("div");
            if (label is not null)
            {
                var heading = admonition.Owner.CreateElement("p");
                heading.TextContent = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(label) + ":";
                replacement.AppendChild(heading);
            }
            foreach (var part in admonition.QuerySelector("td.content")?.ChildNodes.ToList() ?? [])
            {
                replacement.AppendChild(part);
            }
            admonition.Replace(replacement);
        }

        foreach (var callouts in copy.QuerySelectorAll(".colist").ToList())
        {
            var list = callouts.Owner!.CreateElement("ol");
            foreach (var row in callouts.QuerySelectorAll("tr"))
            {
                var item = callouts.Owner.CreateElement("li");
                item.TextContent = AngleSharpHtmlCleaner.TextOf(row.Children.LastOrDefault() ?? row);
                list.AppendChild(item);
            }
            callouts.Replace(list);
        }
        return copy;
    }

    /// <summary>The page's h1 (blog: the article's h1), else the content's first h2 (the steps reference has no h1).</summary>
    private static string? Title(IDocument document, IElement content, bool isBlogPost)
    {
        var heading = (isBlogPost ? document.QuerySelector("article h1") : content.QuerySelector("h1") ?? document.QuerySelector("h1"))
            ?? content.QuerySelector("h2");
        return heading is null ? null : NonEmpty(AngleSharpHtmlCleaner.TextOf(heading));
    }

    /// <summary>"/doc/book/pipeline/jenkinsfile" → "book"; "/doc/pipeline/steps/…" → "pipeline"; blog posts → "blog".</summary>
    private static string? Section(NormalizedUrl url)
    {
        var segments = url.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments is ["blog", ..] ? "blog" : segments.Length > 1 ? segments[1] : null;
    }

    /// <summary>"Stefan Spieker November 27, 2026 ⏱︎ 4 min read" → 2026-11-27 (UTC).</summary>
    private static DateTimeOffset? BylineDate(string byline) =>
        LongDate().Match(byline) is { Success: true } match
        && DateTime.TryParseExact(match.Value, "MMMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? new DateTimeOffset(date, TimeSpan.Zero)
            : null;

    private static string? NonEmpty(string text) => text.Length == 0 ? null : text;

    [GeneratedRegex(@"^/blog/\d{4}/\d{2}/\d{2}/[^/]+$")]
    private static partial Regex BlogPost();

    [GeneratedRegex(@"^https?://plugins\.jenkins\.io/([A-Za-z0-9._-]+)/?$")]
    private static partial Regex PluginLink();

    [GeneratedRegex(@"(January|February|March|April|May|June|July|August|September|October|November|December) \d{1,2}, \d{4}")]
    private static partial Regex LongDate();
}
