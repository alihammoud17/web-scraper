namespace Scraper.Application.Crawling;

/// <summary>The crawler was asked to contact a host that isn't a configured site (no known rate limit).</summary>
public sealed class UnknownSiteException(string authority)
    : InvalidOperationException($"'{authority}' is not a configured site; the crawler only contacts sites in the sites table.")
{
    public string Authority { get; } = authority;
}

/// <summary>A response body (or a rendered page) was larger than the fetcher's size limit.</summary>
public sealed class ResponseTooLargeException(Uri url, long limit)
    : InvalidOperationException($"The response from {url} is larger than {limit} bytes.");

/// <summary>
/// A site answered with a bot challenge (e.g. Cloudflare "Just a moment...", a captcha). Permanent: the crawler never
/// tries to solve, wait out or get around a challenge; the URL is dead-lettered and the operator stops the crawl
/// (docs/compliance/sites.md).
/// </summary>
public sealed class BotChallengeException(Uri url, string evidence)
    : InvalidOperationException($"Bot challenge at {url} ({evidence}); the crawler never bypasses challenges.")
{
    public string Evidence { get; } = evidence;
}
