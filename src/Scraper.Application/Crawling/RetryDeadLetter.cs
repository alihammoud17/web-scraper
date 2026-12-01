namespace Scraper.Application.Crawling;

/// <summary>
/// An admin re-queues a dead-lettered task (<c>POST /dlq/{id}/retry</c>, by the dead-letter entry's id): it starts again
/// from attempt 1 and its job reopens.
/// </summary>
public sealed class RetryDeadLetter(ICrawlStore store, ITaskQueue queue, TimeProvider time)
{
    public async Task<RetryDeadLetterResult> ExecuteAsync(Guid deadLetterId, CancellationToken cancellationToken)
    {
        var result = await store.ResetDeadLetterAsync(deadLetterId, time.GetUtcNow(), cancellationToken);
        if (result is RetryDeadLetterResult.Requeued requeued)
        {
            await queue.PublishAsync([requeued.Message], cancellationToken);
        }
        return result;
    }
}
