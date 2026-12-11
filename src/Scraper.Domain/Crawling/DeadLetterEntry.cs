using Scraper.Domain.Urls;

namespace Scraper.Domain.Crawling;

/// <summary>
/// A queryable copy of a dead-lettered message, so the dashboard can list and re-queue failures
/// (RabbitMQ's DLQ itself can't be queried or joined). One entry per crawl task, per document version for an index
/// job (P16b), or per query job (P17); exactly one of the three ids is set.
/// </summary>
public sealed class DeadLetterEntry
{
    private DeadLetterEntry()
    {
    }

    public Guid Id { get; private set; }

    public DeadLetterKind Kind { get; private set; }

    /// <summary>The crawl task, for a <see cref="DeadLetterKind.Crawl"/> entry; null for an index job.</summary>
    public Guid? CrawlTaskId { get; private set; }

    /// <summary>The version whose index job gave up, for a <see cref="DeadLetterKind.Index"/> entry; null for a crawl task.</summary>
    public Guid? DocumentVersionId { get; private set; }

    /// <summary>The query job's id, for a <see cref="DeadLetterKind.Query"/> entry (P17).</summary>
    public Guid? QueryId { get; private set; }

    /// <summary>The question a query job failed to embed (P17).</summary>
    public string? QueryText { get; private set; }

    /// <summary>The task's site, or for an index job the site of the version's page; null for a query job.</summary>
    public string? SiteId { get; private set; }

    /// <summary>The task's URL, or for an index job the version's page; null for a query job.</summary>
    public NormalizedUrl? Url { get; private set; }

    public string LastError { get; private set; } = null!;

    public int AttemptCount { get; private set; }

    public DateTimeOffset DeadLetteredAt { get; private set; }

    /// <summary>When an operator re-queued the task; null while the entry is still open.</summary>
    public DateTimeOffset? RetriedAt { get; private set; }

    public void MarkRetried(DateTimeOffset at) => RetriedAt = at;

    public static DeadLetterEntry Record(
        Guid crawlTaskId, string siteId, NormalizedUrl url, string lastError, int attemptCount, DateTimeOffset deadLetteredAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentNullException.ThrowIfNull(url);
        ArgumentException.ThrowIfNullOrWhiteSpace(lastError);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attemptCount);
        return new DeadLetterEntry
        {
            Id = Guid.CreateVersion7(),
            Kind = DeadLetterKind.Crawl,
            CrawlTaskId = crawlTaskId,
            SiteId = siteId,
            Url = url,
            LastError = lastError,
            AttemptCount = attemptCount,
            DeadLetteredAt = deadLetteredAt,
        };
    }
}
