namespace Scraper.Contracts;

/// <summary>
/// An item of <c>GET /sites</c>: a configured crawl target. FetchMode is "Http" or "Browser"; the rate is the polite
/// request ceiling shared by all workers.
/// </summary>
public sealed record SiteSummary(string Id, string Name, string BaseUrl, string FetchMode, decimal RequestsPerSecond, int MaxDepth, int MaxPages);
