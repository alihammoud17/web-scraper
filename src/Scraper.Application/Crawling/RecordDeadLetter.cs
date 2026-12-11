namespace Scraper.Application.Crawling;

/// <summary>
/// Writes a dead-letter entry for a message that reached a dead-letter queue, whichever way it got there
/// (a worker gave up, or the broker's delivery limit / a rejection), then checks whether the crawl job is done.
/// </summary>
public sealed class RecordDeadLetter(ICrawlStore store, TimeProvider time)
{
    public async Task ExecuteAsync(DeadLetterNotice notice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        await store.RecordDeadLetterAsync(notice, time.GetUtcNow(), cancellationToken);
        await store.TryCompleteJobAsync(notice.Message.JobId, cancellationToken);
    }

    /// <summary>An index job's dead letter (P16b): no crawl job to complete.</summary>
    public Task ExecuteIndexAsync(IndexDeadLetterNotice notice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        return store.RecordIndexDeadLetterAsync(notice, time.GetUtcNow(), cancellationToken);
    }

    /// <summary>A query job's dead letter (P17): no crawl job to complete.</summary>
    public Task ExecuteQueryAsync(QueryDeadLetterNotice notice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        return store.RecordQueryDeadLetterAsync(notice, time.GetUtcNow(), cancellationToken);
    }
}
