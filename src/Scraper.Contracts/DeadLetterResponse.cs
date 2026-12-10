namespace Scraper.Contracts;

/// <summary>
/// An item of <c>GET /dlq</c>: a crawl task or an index job (<see cref="Kind"/> <c>Crawl</c> or <c>Index</c>) that failed
/// permanently or ran out of retries. Retry it with <c>POST /dlq/{Id}/retry</c>. An index job has no task or crawl:
/// <see cref="TaskId"/> and <see cref="CrawlJobId"/> are null, <see cref="DocumentVersionId"/> is set, and the site and
/// URL are the version's page.
/// </summary>
public sealed record DeadLetterResponse(
    Guid Id,
    string Kind,
    Guid? TaskId,
    Guid? CrawlJobId,
    Guid? DocumentVersionId,
    string SiteId,
    string Url,
    string LastError,
    int AttemptCount,
    DateTimeOffset DeadLetteredAt);
