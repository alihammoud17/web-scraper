using Scraper.Domain.Crawling;

namespace Scraper.Application.Crawling;

public abstract record CancelCrawlResult
{
    private CancelCrawlResult()
    {
    }

    public sealed record Cancelled : CancelCrawlResult;

    public sealed record NotFound : CancelCrawlResult;

    public sealed record AlreadyFinished(CrawlJobStatus Status) : CancelCrawlResult;
}

/// <summary>
/// An admin stops a crawl (<c>POST /crawls/{id}/cancel</c>): a pending or running job becomes Cancelled. Nothing is
/// deleted and nothing is taken out of the shared queue: the workers skip every remaining task of a cancelled job without
/// fetching it ("job stopped", see <see cref="ProcessCrawlTask"/>), and a task already being fetched finishes.
/// </summary>
public sealed class CancelCrawl(ICrawlStore store, TimeProvider time)
{
    public Task<CancelCrawlResult> ExecuteAsync(Guid jobId, CancellationToken cancellationToken) =>
        store.CancelJobAsync(jobId, time.GetUtcNow(), cancellationToken);
}
