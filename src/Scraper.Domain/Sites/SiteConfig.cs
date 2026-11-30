using System.Text.RegularExpressions;
using Scraper.Domain.Urls;

namespace Scraper.Domain.Sites;

/// <summary>
/// How one target site is crawled. Stored as a database row (seeded by a migration) so crawl jobs
/// can reference it and the dashboard can show it.
/// </summary>
public sealed partial class SiteConfig
{
    private SiteConfig()
    {
    }

    public SiteConfig(
        string id,
        string name,
        NormalizedUrl baseUrl,
        IReadOnlyList<NormalizedUrl> seedUrls,
        IReadOnlyList<string> allowedPathPrefixes,
        FetchMode fetchMode,
        RateLimit rateLimit,
        int maxDepth,
        int maxPages,
        IReadOnlyList<string>? excludedPathPatterns = null,
        IReadOnlyList<string>? paginationPathPatterns = null,
        string? renderReadySelector = null)
    {
        if (!SiteKey().IsMatch(id ?? string.Empty))
        {
            throw new ArgumentException("A site id is a short lowercase key such as 'jenkins-io'.", nameof(id));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentNullException.ThrowIfNull(rateLimit);
        if (seedUrls is null || seedUrls.Count == 0)
        {
            throw new ArgumentException("A site needs at least one seed URL.", nameof(seedUrls));
        }
        ArgumentNullException.ThrowIfNull(allowedPathPrefixes);
        if (allowedPathPrefixes.Any(p => !p.StartsWith('/')))
        {
            throw new ArgumentException("Path prefixes start with '/'.", nameof(allowedPathPrefixes));
        }
        if (excludedPathPatterns?.Any(p => !p.StartsWith('/')) == true)
        {
            throw new ArgumentException("Excluded path patterns start with '/'.", nameof(excludedPathPatterns));
        }
        if (paginationPathPatterns?.Any(p => !p.StartsWith('/')) == true)
        {
            throw new ArgumentException("Pagination path patterns start with '/'.", nameof(paginationPathPatterns));
        }
        if (fetchMode == FetchMode.Browser && string.IsNullOrWhiteSpace(renderReadySelector))
        {
            throw new ArgumentException("A browser site needs a render-ready selector: the browser waits for it, not for network idle.", nameof(renderReadySelector));
        }
        ArgumentOutOfRangeException.ThrowIfNegative(maxDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPages);

        Id = id!;
        Name = name;
        BaseUrl = baseUrl;
        SeedUrls = seedUrls;
        AllowedPathPrefixes = allowedPathPrefixes;
        FetchMode = fetchMode;
        RateLimit = rateLimit;
        MaxDepth = maxDepth;
        MaxPages = maxPages;
        ExcludedPathPatterns = excludedPathPatterns ?? [];
        PaginationPathPatterns = paginationPathPatterns ?? [];
        RenderReadySelector = string.IsNullOrWhiteSpace(renderReadySelector) ? null : renderReadySelector;
    }

    /// <summary>Readable natural key, e.g. <c>jenkins-io</c>, <c>jenkins-community</c>, <c>artifacthub</c>.</summary>
    public string Id { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public NormalizedUrl BaseUrl { get; private set; } = null!;

    public IReadOnlyList<NormalizedUrl> SeedUrls { get; private set; } = [];

    /// <summary>Only URLs under these paths are crawled (e.g. the forum stays on <c>/t</c>, <c>/latest</c> and <c>/c</c>). Empty means the whole site.</summary>
    public IReadOnlyList<string> AllowedPathPrefixes { get; private set; } = [];

    public FetchMode FetchMode { get; private set; }

    public RateLimit RateLimit { get; private set; } = null!;

    public int MaxDepth { get; private set; }

    public int MaxPages { get; private set; }

    /// <summary>
    /// Paths never crawled even when robots.txt allows them, in robots.txt syntax (<c>*</c> wildcard, <c>$</c> end anchor),
    /// matched against path and query: e.g. the forum's user pages (<c>/u/</c>, personal data) and per-topic alternates
    /// (<c>/t/*.md$</c>). Checked before any request, like the prefixes.
    /// </summary>
    public IReadOnlyList<string> ExcludedPathPatterns { get; private set; } = [];

    /// <summary>
    /// The site's listing pages, in robots.txt syntax, matched against path and query: e.g. the forum's <c>/latest</c>
    /// (with its <c>?page=N</c> pages) and category listings <c>/c/</c>. Moving from one listing page to another doesn't
    /// count as a depth level (see <see cref="ChildDepth"/>), so a crawl can page through 500+ listing pages at depth 0
    /// and still take the topics they list at depth 1. Empty: every link is one level deeper.
    /// </summary>
    public IReadOnlyList<string> PaginationPathPatterns { get; private set; } = [];

    /// <summary>
    /// For <see cref="FetchMode.Browser"/> sites (required there): a CSS selector list that is present once a page has
    /// rendered, e.g. a search page's package cards, a package page's README, or the app's "not found" view. The browser
    /// waits for it after <c>DOMContentLoaded</c> instead of waiting for network idle (ADR 0005). Null for HTTP sites.
    /// </summary>
    public string? RenderReadySelector { get; private set; }

    /// <summary>
    /// Whether a URL belongs to this site's crawl: same scheme and authority (host and port) as
    /// <see cref="BaseUrl"/>, and a path under one of <see cref="AllowedPathPrefixes"/> (all paths when
    /// the list is empty), and not matching any of <see cref="ExcludedPathPatterns"/>. A prefix matches whole segments: <c>/doc</c> covers <c>/doc/…</c>
    /// but not <c>/docfoo</c>.
    /// </summary>
    public bool IsInScope(NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Scheme != BaseUrl.Scheme || url.Authority != BaseUrl.Authority)
        {
            return false;
        }
        if (AllowedPathPrefixes.Count > 0 && !AllowedPathPrefixes.Any(prefix => IsUnder(url.Path, prefix)))
        {
            return false;
        }
        if (ExcludedPathPatterns.Count == 0)
        {
            return true;
        }
        var path = Robots.RobotsPattern.NormalizeEncoding(url.PathAndQuery);
        return !ExcludedPathPatterns.Any(pattern => new Robots.RobotsPattern(pattern).Matches(path));
    }

    /// <summary>Whether <paramref name="url"/> is one of this site's listing pages (<see cref="PaginationPathPatterns"/>).</summary>
    public bool IsListingPage(NormalizedUrl url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (PaginationPathPatterns.Count == 0)
        {
            return false;
        }
        var path = Robots.RobotsPattern.NormalizeEncoding(url.PathAndQuery);
        return PaginationPathPatterns.Any(pattern => new Robots.RobotsPattern(pattern).Matches(path));
    }

    /// <summary>
    /// The depth of a link <paramref name="child"/> found on <paramref name="parent"/> (crawled at
    /// <paramref name="parentDepth"/>), or <c>null</c> when it would be deeper than <see cref="MaxDepth"/>. A listing page
    /// linked from a listing page (the next page, a category listing) stays at the parent's depth; every other link is
    /// one level deeper, including a listing linked from a topic, so topics can't restart the pagination.
    /// </summary>
    public int? ChildDepth(NormalizedUrl parent, int parentDepth, NormalizedUrl child)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(child);
        var depth = IsListingPage(parent) && IsListingPage(child) ? parentDepth : parentDepth + 1;
        return depth <= MaxDepth ? depth : null;
    }

    private static bool IsUnder(string path, string prefix)
    {
        var trimmed = prefix.TrimEnd('/');
        return trimmed.Length == 0
            || path.Equals(trimmed, StringComparison.Ordinal)
            || path.StartsWith(trimmed + "/", StringComparison.Ordinal);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,31}$")]
    private static partial Regex SiteKey();
}
