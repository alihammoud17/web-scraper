using Scraper.Domain.Sites;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Persistence.Configurations;

/// <summary>
/// The three target sites (Jenkins &amp; CI/CD automation theme, ADR 0014) and the local test sites, seeded by migration.
/// Rates are deliberately conservative and explained in docs/compliance/sites.md; a model test keeps every real site at
/// 1 req/s or less.
/// </summary>
internal static class SiteSeed
{
    public static readonly SiteConfig[] All =
    [
        // Site A, static: documentation and blog posts. 1 req/s (a CDN-served project site); depth 2 and 300 pages from the
        // docs and blog indexes take about 5 minutes. 300, not 150: P8's live run turned 57 of 150 fetches into documents
        // (most others were 301s to the trailing-slash form of a link), so 300 gives the 100+ documents P9 needs.
        // No robots.txt exists (404 = allow all); scope is our prefixes.
        Site("jenkins-io", "jenkins.io", "https://www.jenkins.io/", ["/doc", "/blog"], FetchMode.Http, 1m, maxDepth: 2, maxPages: 300,
            seedUrls: ["https://www.jenkins.io/doc/", "https://www.jenkins.io/blog/"]),

        // Site B, JS-rendered: Tekton tasks and pipelines, Argo templates, fetched with Playwright. One navigation costs the
        // site 13-33 requests, so 0.2 req/s. Seeds: search pages 1-7 of the three kinds (20 packages each, 140 in all, for
        // the 100+ documents P9 needs); the search's pagination is buttons, not links, so the pages are seeded. Depth 1:
        // search pages -> packages. Scope: only the three kinds (package pages also link Helm charts, KCL modules and
        // Tekton step actions). 147 navigations / 0.2 req/s = about 12.5 minutes; budget 160 leaves room for redirects.
        Site("artifacthub", "Artifact Hub", "https://artifacthub.io/",
            ["/packages/search", "/packages/tekton-task", "/packages/tekton-pipeline", "/packages/argo-template"], FetchMode.Browser, 0.2m,
            maxDepth: 1, maxPages: 160,
            seedUrls: [.. Enumerable.Range(1, 7).Select(page => $"https://artifacthub.io/packages/search?kind=7&kind=11&kind=18&sort=relevance&page={page}")],
            renderReadySelector: ArtifactHubReady),

        // Site C, paginated forum (Discourse, crawler HTML). 0.5 req/s (community-run). Listing pages (/latest?page=N and
        // category listings /c/...) are pagination: they stay at depth 0, and the topics they list are depth 1 (maxDepth 1).
        // 600 pages (about 20-25 listings of 30 topics plus about 575 topics) take 20 minutes and leave 100 pages of margin
        // over the brief's 500 for redirects and duplicate listing URLs. User pages (/u/, personal data) and per-topic
        // .md/.rss alternates are excluded even where robots.txt allows them.
        Site("jenkins-community", "Jenkins community forum", "https://community.jenkins.io/", ["/t", "/latest", "/c"], FetchMode.Http, 0.5m,
            maxDepth: 1, maxPages: 600, seedUrls: ["https://community.jenkins.io/latest"],
            excludedPathPatterns: ["/u/", "/t/*.md$", "/t/*.rss$", "/t/*/print"],
            paginationPathPatterns: ["/latest", "/c/"]),

        // Local test site (tools/Scraper.TestSite, the "testsite" compose service): rate-limit proof, failure demos
        // and the 585-page benchmark tree. Only reachable inside the compose network.
        Site("testsite", "Scraper Test Site", "http://testsite:8080/", [], FetchMode.Http, 5m, maxDepth: 3, maxPages: 1000),

        // The same TestSite container under a second host name (a compose network alias), with a rate limit high enough
        // that the worker count, not the limit, sets the pace: only for the 1/2/4-worker benchmark. Sites are matched by
        // authority, so it gets its own row, token bucket and robots.txt cache, and testsite stays at 5 req/s.
        Site("testsite-bench", "Scraper Test Site (benchmark profile)", "http://testsite-bench:8080/", [], FetchMode.Http, 200m, maxDepth: 3, maxPages: 1000),

        // A fourth host name for the same container, the browser-fetcher demo: /js pages whose links only exist after their
        // script has run, so plain HTTP finds none of them. Rendered once the script has filled #links.
        Site("testsite-browser", "Scraper Test Site (browser demo)", "http://testsite-browser:8080/", ["/js"], FetchMode.Browser, 5m,
            maxDepth: 2, maxPages: 50, seedUrls: ["http://testsite-browser:8080/js/1"], renderReadySelector: "#links a"),

        // A third host name for the same container, for the versioning demo: only /editable pages, never expanded (depth 0).
        // Incremental crawls re-check every known page of a site, and testsite already knows ~1,000 benchmark pages
        // (minutes at 5 req/s); this site only ever knows the demo's editable pages, so its incremental crawls take seconds.
        Site("testsite-versions", "Scraper Test Site (versioning demo)", "http://testsite-versions:8080/", ["/editable"], FetchMode.Http, 5m,
            maxDepth: 0, maxPages: 100, seedUrls: ["http://testsite-versions:8080/editable/demo"]),
    ];

    /// <summary>
    /// When an Artifact Hub page has rendered (P9 captures and live run): a package page once its **star count** shows (it
    /// comes from the last API call, after the README, and also exists on packages without a README), the app's "not
    /// found" view, or a search page's package cards. Cards exclude related-package links, links inside the README and
    /// in-page anchors (<c>#parameters</c>, <c>#views</c>): any of those matched on package pages before the star count did.
    /// </summary>
    private const string ArtifactHubReady =
        "div:has(button[aria-label='Star package']) > span.badge, [class*='noDataWrapper'], "
        + "a[href^='/packages/tekton-']:not([data-testid='relatedPackageLink']):not([data-testid='readme'] a):not([href*='#']), "
        + "a[href^='/packages/argo-']:not([data-testid='relatedPackageLink']):not([data-testid='readme'] a):not([href*='#'])";

    private static SiteConfig Site(
        string id, string name, string baseUrl, string[] allowedPathPrefixes, FetchMode fetchMode,
        decimal requestsPerSecond, int maxDepth, int maxPages, string[]? seedUrls = null, string[]? excludedPathPatterns = null,
        string[]? paginationPathPatterns = null, string? renderReadySelector = null)
    {
        var url = NormalizedUrl.Create(baseUrl);
        NormalizedUrl[] seeds = seedUrls is null ? [url] : [.. seedUrls.Select(NormalizedUrl.Create)];
        return new SiteConfig(
            id, name, url, seeds, allowedPathPrefixes, fetchMode, new RateLimit(requestsPerSecond), maxDepth, maxPages, excludedPathPatterns,
            paginationPathPatterns, renderReadySelector);
    }
}
