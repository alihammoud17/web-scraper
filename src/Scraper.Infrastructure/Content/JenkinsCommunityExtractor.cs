using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Content;

/// <summary>
/// Jenkins community forum topics (<c>/t/&lt;slug&gt;/&lt;id&gt;</c>), read from the plain HTML Discourse serves to crawler
/// user agents (ours is one): never the <c>.json</c> API. One <c>div.crawler-post</c> per post: each becomes a heading
/// "#N · handle · date" (plus "· accepted answer") followed by its body, so attribution stays in the text Phase 2 cites
/// (posts are CC BY 3.0). The category is read outside the "related topics" list at the bottom, which repeats other topics'
/// category names, tags and view counts; the topic's own tags come from its keywords meta. Likes (the posts' upvotes) and the reply count are metrics,
/// never hashed (ADR 0009); a new reply still adds a post block, so it creates a new version. The topic page has no view
/// count, so views stay empty. Only handles are stored: no profile pages, avatars or emails (docs/compliance/sites.md).
/// </summary>
public sealed partial class JenkinsCommunityExtractor(AngleSharpHtmlCleaner cleaner) : IContentExtractor
{
    private static readonly HtmlParser Parser = new();

    public string SiteId => ForumTopicFields.SiteKey;

    public ExtractionResult Extract(string html, NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(url);
        if (!TopicPage().IsMatch(url.Path))
        {
            return new ExtractionResult.NotADocument(); // listings (/latest, /c/…) and anything else
        }

        using var document = Parser.ParseDocument(html);
        var posts = document.QuerySelectorAll("div.crawler-post[id^='post_']").ToList();
        if (posts.Count == 0)
        {
            return new ExtractionResult.Failed("no posts (crawler HTML not served?)");
        }

        var title = document.QuerySelector("h1") is { } h1 ? NonEmpty(AngleSharpHtmlCleaner.TextOf(h1)) : null;
        var category = OutsideRelatedTopics(document, ".topic-category").FirstOrDefault()?.QuerySelectorAll(".category-name")
            .Select(AngleSharpHtmlCleaner.TextOf).LastOrDefault(t => t.Length > 0); // the most specific breadcrumb entry
        // The crawler view shows no tag list for the topic itself (every tag link on the page belongs to a related topic);
        // the topic's own tags are the QAPage's keywords meta, comma-separated.
        var tags = (document.QuerySelector("[itemtype$='schema.org/QAPage'] > meta[itemprop='keywords']")?.GetAttribute("content") ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();

        var blocks = new List<Block>();
        int? acceptedPost = null;
        long likes = 0;
        foreach (var post in posts)
        {
            var number = int.Parse(post.Id!["post_".Length..], CultureInfo.InvariantCulture);
            var handle = Handle(post);
            var date = Date(post);
            var accepted = post.GetAttribute("itemprop") == "acceptedAnswer";
            if (accepted)
            {
                acceptedPost = number;
            }
            likes += UpvoteCount(post) ?? 0;
            blocks.Add(ContentBlock.Heading(
                $"#{number} · {handle ?? "unknown"} · {date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "undated"}{(accepted ? " · accepted answer" : "")}", 3));
            if (post.QuerySelector(".post[itemprop='text']") is { } body)
            {
                blocks.AddRange(cleaner.ToBlocks(body));
            }
        }

        var first = posts[0];
        var replies = document.QuerySelector("meta[itemprop='answerCount']")?.GetAttribute("content") is { } count
            && long.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : posts.Count - 1;
        var plugins = posts.SelectMany(p => p.QuerySelectorAll("a[href]"))
            .Select(a => PluginLink().Match(a.GetAttribute("href")!))
            .Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var fields = new ForumTopicFields(category, tags, Handle(first), Date(first), acceptedPost);
        return new ExtractionResult.Extracted(new DocumentCandidate(
            SiteId, url, DocumentKind.ForumTopic, title, VehicleName: null, Date(first), fields, blocks,
            new ContentMetrics(Downloads: null, Likes: likes, Views: null, Replies: replies), PluginIds: plugins));
    }

    /// <summary>
    /// Elements matching the selector that belong to this topic, not to the "related topics" list (which repeats other
    /// topics' categories and tags). Discourse puts the topic's breadcrumb above the posts and its tag list below them.
    /// </summary>
    private static IEnumerable<IElement> OutsideRelatedTopics(IDocument document, string selector) =>
        document.QuerySelectorAll(selector).Where(e => e.Closest("#related-topics, .more-topics__list, table.topic-list") is null);

    private static string? Handle(IElement post) =>
        post.QuerySelector(".creator [itemprop='name']") is { } name ? NonEmpty(AngleSharpHtmlCleaner.TextOf(name)) : null;

    private static DateTimeOffset? Date(IElement post) =>
        post.QuerySelector("time[datetime]")?.GetAttribute("datetime") is { } value
        && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToUniversalTime()
            : null;

    private static long? UpvoteCount(IElement post) =>
        post.QuerySelector("meta[itemprop='upvoteCount']")?.GetAttribute("content") is { } value
        && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;

    private static string? NonEmpty(string text) => text.Length == 0 ? null : text;

    [GeneratedRegex(@"^/t/[^/]+/\d+$")]
    private static partial Regex TopicPage();

    [GeneratedRegex(@"^https?://plugins\.jenkins\.io/([A-Za-z0-9._-]+)/?$")]
    private static partial Regex PluginLink();
}
