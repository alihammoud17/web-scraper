namespace Scraper.Contracts;

/// <summary>How many of a crawl's tasks are in each status (zeros included).</summary>
public sealed record TaskStatusCounts(int Queued, int InProgress, int Succeeded, int Failed, int DeadLettered, int Skipped, int Total);

/// <summary>An item of <c>GET /crawls</c>. Mode is "Full" or "Incremental"; status "Pending", "Running", "Completed", "Failed" or "Cancelled".</summary>
public sealed record CrawlSummary(
    Guid Id,
    string SiteId,
    string Mode,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    TaskStatusCounts Tasks);

/// <summary>A task that is failing (retrying) or was dead-lettered, with its last error.</summary>
public sealed record CrawlTaskError(Guid TaskId, string Url, string Status, int AttemptCount, string? LastError, DateTimeOffset? CompletedAt);

/// <summary>
/// Body of <c>GET /crawls/{id}</c>: the crawl, its task counts, how many tasks are failing or dead-lettered
/// (<see cref="ErrorCount"/>) and the 50 most recent of them.
/// </summary>
public sealed record CrawlProgressResponse(
    Guid Id,
    string SiteId,
    string Mode,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    TaskStatusCounts Tasks,
    int ErrorCount,
    IReadOnlyList<CrawlTaskError> Errors);

/// <summary>Body of a 202 from <c>POST /crawls/{id}/cancel</c>: the crawl's new status ("Cancelled").</summary>
public sealed record CancelCrawlResponse(Guid Id, string Status);
