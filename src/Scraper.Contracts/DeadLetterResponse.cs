namespace Scraper.Contracts;

/// <summary>
/// An item of <c>GET /dlq</c>: a task that failed permanently or ran out of retries. Retry it with
/// <c>POST /dlq/{Id}/retry</c>.
/// </summary>
public sealed record DeadLetterResponse(
    Guid Id,
    Guid TaskId,
    Guid CrawlJobId,
    string SiteId,
    string Url,
    string LastError,
    int AttemptCount,
    DateTimeOffset DeadLetteredAt);
