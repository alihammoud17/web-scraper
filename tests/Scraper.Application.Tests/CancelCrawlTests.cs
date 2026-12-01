using Scraper.Application.Crawling;
using Scraper.Domain.Crawling;

namespace Scraper.Application.Tests;

public class CancelCrawlTests
{
    private readonly CrawlFakes _fakes = new();

    [Fact]
    public async Task Cancels_the_job_at_the_current_time()
    {
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var jobId = Guid.CreateVersion7();
        _fakes.Store.CancelResult = new CancelCrawlResult.Cancelled();

        var result = await new CancelCrawl(_fakes.Store, new FixedClock(now)).ExecuteAsync(jobId, CancellationToken.None);

        Assert.IsType<CancelCrawlResult.Cancelled>(result);
        Assert.Equal([(jobId, now)], _fakes.Store.CancelCalls);
        Assert.Empty(_fakes.Queue.Published); // nothing is published or purged: workers skip the remaining tasks
    }

    [Fact]
    public async Task Reports_a_job_that_already_finished()
    {
        _fakes.Store.CancelResult = new CancelCrawlResult.AlreadyFinished(CrawlJobStatus.Completed);

        var result = await new CancelCrawl(_fakes.Store, TimeProvider.System).ExecuteAsync(Guid.CreateVersion7(), CancellationToken.None);

        Assert.Equal(CrawlJobStatus.Completed, Assert.IsType<CancelCrawlResult.AlreadyFinished>(result).Status);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
