namespace Scraper.Contracts;

/// <summary>
/// An item of <c>GET /dlq</c>: a crawl task or an index job (<see cref="Kind"/> <c>Crawl</c> or <c>Index</c>) that failed
/// permanently or ran out of retries, or a query job (<c>Query</c>) that failed. Retry a crawl task or an index job with
/// <c>POST /dlq/{Id}/retry</c>. An index job has no task or crawl: <see cref="TaskId"/> and <see cref="CrawlJobId"/> are
/// null, <see cref="DocumentVersionId"/> is set, and the site and URL are the version's page. A query job has only
/// <see cref="QueryText"/>, the question it failed to embed: no task, version, site or URL.
/// </summary>
public sealed record DeadLetterResponse(
    Guid Id,
    string Kind,
    Guid? TaskId,
    Guid? CrawlJobId,
    Guid? DocumentVersionId,
    string? QueryText,
    string? SiteId,
    string? Url,
    string LastError,
    int AttemptCount,
    DateTimeOffset DeadLetteredAt);
