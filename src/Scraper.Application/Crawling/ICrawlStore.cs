using Scraper.Domain.Crawling;

namespace Scraper.Application.Crawling;

/// <summary>
/// Crawl state in the database. Every write is idempotent (natural-key unique constraints plus guarded
/// updates), so processing the same message twice leaves the same rows (ADR 0010, ADR 0012).
/// </summary>
public interface ICrawlStore
{
    /// <summary>Creates the job and its seed tasks in one transaction.</summary>
    Task CreateJobAsync(CrawlJob job, IReadOnlyList<CrawlTask> seeds, CancellationToken cancellationToken);

    Task MarkJobFailedAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Claims the task for an attempt (status InProgress, attempt count + 1). False when the task is
    /// already terminal (a duplicate delivery) or doesn't exist. A stale InProgress can be claimed again.
    /// </summary>
    Task<bool> TryStartTaskAsync(Guid taskId, CancellationToken cancellationToken);

    Task<TaskContext> GetTaskContextAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>
    /// One transaction: page, fetch, links, child tasks and the task's final status. Returns this task's
    /// children that are still queued and the version it created, if any, so the caller can publish their jobs after the commit.
    /// </summary>
    Task<TaskCommitted> CompleteTaskAsync(TaskCompletion completion, CancellationToken cancellationToken);

    /// <summary>Children of a task that are still queued (re-published when the parent is redelivered).</summary>
    Task<IReadOnlyList<CrawlTaskMessage>> GetQueuedChildrenAsync(Guid parentTaskId, CancellationToken cancellationToken);

    /// <summary>The current version of the task's page, if it has a document (its index job is re-published on redelivery).</summary>
    Task<Guid?> GetPageVersionAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>The attempt failed and will be retried through the queue.</summary>
    Task RecordRetryAsync(Guid taskId, string error, CancellationToken cancellationToken);

    /// <summary>Upserts the dead-letter entry (one per task) and marks the task dead-lettered.</summary>
    Task RecordDeadLetterAsync(DeadLetterNotice notice, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Upserts the dead-letter entry of an index job (one per version), with the site and URL of the version's page.</summary>
    Task RecordIndexDeadLetterAsync(IndexDeadLetterNotice notice, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Inserts the dead-letter entry of a query job (one per job id) with the question; no site or URL (P17).</summary>
    Task RecordQueryDeadLetterAsync(QueryDeadLetterNotice notice, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// Re-queues the work of a dead-letter entry (by the entry's id, as <c>GET /dlq</c> lists it) from attempt 1: a crawl
    /// task (its job reopens) or an index job. A query job's entry is not retryable.
    /// </summary>
    Task<RetryDeadLetterResult> ResetDeadLetterAsync(Guid deadLetterId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// The site's known page URLs, oldest first, at most <paramref name="limit"/>, including pages marked removed (an
    /// incremental crawl re-checks them, so a page that came back is restored).
    /// </summary>
    Task<IReadOnlyList<Domain.Urls.NormalizedUrl>> GetKnownPageUrlsAsync(string siteId, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Cancels a pending or running job in one guarded update (sets <c>finished_at</c>). A job that already finished is
    /// left as it is and reported with its status.
    /// </summary>
    Task<CancelCrawlResult> CancelJobAsync(Guid jobId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Marks a running job completed when none of its tasks is queued, in progress or awaiting a retry.</summary>
    Task<bool> TryCompleteJobAsync(Guid jobId, CancellationToken cancellationToken);
}

/// <summary>What processing needs to know about a task's job and its page's last validators.</summary>
public sealed record TaskContext(CrawlJobStatus JobStatus, CrawlMode Mode, string? ETag, DateTimeOffset? LastModified);

public enum TaskOutcome
{
    Succeeded,
    PageRemoved,
    Skipped,
}

/// <summary>A child URL to enqueue: a link one level deeper, or a redirect target at the same depth.</summary>
public sealed record ChildTask(Domain.Urls.NormalizedUrl Url, int Depth);

/// <summary>
/// Everything one successful (or skipped) attempt writes, in a single transaction: page, fetch, links, children, the
/// task's status and the processed content (a document version, or a rejection). Null content means none.
/// </summary>
public sealed record TaskCompletion(
    CrawlTaskMessage Message,
    TaskOutcome Outcome,
    FetchResult? Result,
    Domain.Sites.FetchMode FetchMode,
    IReadOnlyList<DiscoveredLink> Links,
    IReadOnlyList<ChildTask> Children,
    string? SkipReason,
    DateTimeOffset At,
    TaskContent? Content = null);

/// <summary>What a committed task left to publish: its still-queued children and the version it created (null if none).</summary>
public sealed record TaskCommitted(IReadOnlyList<CrawlTaskMessage> Children, Guid? NewVersionId);

/// <summary>What processing made of a fetched page.</summary>
public abstract record TaskContent
{
    private TaskContent()
    {
    }

    /// <summary>
    /// Nothing to store: a listing or tool page, a 304/404/redirect, a non-HTML body, or a site without an extractor.
    /// </summary>
    public sealed record None : TaskContent;

    /// <summary>A valid document: stored as a new version only if its content hash is new for the page.</summary>
    public sealed record Document(Content.ValidDocument Valid) : TaskContent;

    /// <summary>The candidate failed validation or the extractor failed: stored with its reasons.</summary>
    public sealed record Rejected(IReadOnlyList<string> Reasons, string? Title) : TaskContent;
}

/// <summary>Why and after how many attempts a task was given up.</summary>
public sealed record DeadLetterNotice(CrawlTaskMessage Message, string Reason);

/// <summary>Why and after how many attempts an index job was given up.</summary>
public sealed record IndexDeadLetterNotice(Ai.IndexJobMessage Message, string Reason);

/// <summary>Why a query job (P17) failed. Query jobs are never retried, so it failed on its one attempt.</summary>
public sealed record QueryDeadLetterNotice(Ai.QueryEmbeddingJob Job, string Reason);

public abstract record RetryDeadLetterResult
{
    private RetryDeadLetterResult()
    {
    }

    public sealed record Requeued(CrawlTaskMessage Message) : RetryDeadLetterResult;

    /// <summary>An index job's entry: its job goes back on the index queue from attempt 1.</summary>
    public sealed record RequeuedIndex(Ai.IndexJobMessage Message) : RetryDeadLetterResult;

    public sealed record NotFound : RetryDeadLetterResult;

    public sealed record NotDeadLettered(CrawlTaskStatus Status) : RetryDeadLetterResult;

    /// <summary>An index job's entry that was already retried (index jobs have no task status to check).</summary>
    public sealed record AlreadyRetried : RetryDeadLetterResult;

    /// <summary>A query job's entry (P17): the API stopped waiting for its answer long ago, so there is nothing to retry.</summary>
    public sealed record NotRetryable : RetryDeadLetterResult;

    /// <summary>The task's job was cancelled: a retry would be skipped at once, and must not restart the crawl.</summary>
    public sealed record JobCancelled(Guid JobId) : RetryDeadLetterResult;
}
