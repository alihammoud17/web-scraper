namespace Scraper.Application.Crawling;

/// <summary>
/// An admin re-queues a dead letter (<c>POST /dlq/{id}/retry</c>, by the dead-letter entry's id): a crawl task starts again
/// from attempt 1 and its job reopens; an index job goes back on the index queue from attempt 1.
/// </summary>
public sealed class RetryDeadLetter(ICrawlStore store, ITaskQueue queue, Ai.IIndexQueue index, TimeProvider time)
{
    public async Task<RetryDeadLetterResult> ExecuteAsync(Guid deadLetterId, CancellationToken cancellationToken)
    {
        var result = await store.ResetDeadLetterAsync(deadLetterId, time.GetUtcNow(), cancellationToken);
        switch (result)
        {
            case RetryDeadLetterResult.Requeued requeued:
                await queue.PublishAsync([requeued.Message], cancellationToken);
                break;
            case RetryDeadLetterResult.RequeuedIndex requeuedIndex:
                await index.PublishAsync([requeuedIndex.Message], cancellationToken);
                break;
        }
        return result;
    }
}
