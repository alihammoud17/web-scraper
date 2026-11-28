using Scraper.Application.Crawling;
using Scraper.Domain.Crawling;

namespace Scraper.Application.Tests;

/// <summary>Full vs incremental crawls: an incremental crawl re-checks every known page, so disappeared pages are noticed.</summary>
public class StartCrawlIncrementalTests
{
    private readonly CrawlFakes _fakes = new();

    private StartCrawl UseCase => new(_fakes.Store, _fakes.Sites, _fakes.Queue, _fakes.Seen, _fakes.Budget, TimeProvider.System);

    [Fact]
    public async Task An_incremental_crawl_enqueues_the_seeds_and_every_known_page_at_the_depth_limit()
    {
        _fakes.Store.KnownPages.AddRange(["http://testsite:8080/", "http://testsite:8080/editable/a", "http://testsite:8080/editable/gone"]);

        var started = Assert.IsType<StartCrawlResult.Started>(
            await UseCase.ExecuteAsync(new StartCrawlCommand("testsite", CrawlMode.Incremental), CancellationToken.None));

        var depths = _fakes.Queue.Published.ToDictionary(m => m.Url, m => m.Depth);
        Assert.Equal(3, started.SeedCount);
        Assert.Equal(0, depths["http://testsite:8080/"]); // the seed, not duplicated as a known page
        Assert.Equal(CrawlFakes.TestSite.MaxDepth, depths["http://testsite:8080/editable/a"]); // fetched, not expanded
        Assert.Equal(CrawlFakes.TestSite.MaxDepth, depths["http://testsite:8080/editable/gone"]); // will answer 404/410 → removed
        Assert.All(_fakes.Queue.Published, m => Assert.Contains(m.Url, _fakes.Seen.Seen));
        Assert.Equal(CrawlMode.Incremental, _fakes.Store.Created!.Value.Job.Mode);
    }

    [Fact]
    public async Task A_full_crawl_enqueues_only_the_seeds()
    {
        _fakes.Store.KnownPages.AddRange(["http://testsite:8080/editable/a", "http://testsite:8080/editable/b"]);

        await UseCase.ExecuteAsync(new StartCrawlCommand("testsite", CrawlMode.Full), CancellationToken.None);

        Assert.Equal(["http://testsite:8080/"], _fakes.Queue.Published.Select(m => m.Url));
    }

    [Fact]
    public async Task Known_pages_are_capped_by_the_site_page_limit_and_must_be_in_scope()
    {
        _fakes.Store.KnownPages.AddRange(Enumerable.Range(0, 150).Select(i => $"http://testsite:8080/page/{i}"));
        _fakes.Store.KnownPages.Insert(0, "http://elsewhere.example/page"); // out of scope (e.g. after a prefix change)

        await UseCase.ExecuteAsync(new StartCrawlCommand("testsite", CrawlMode.Incremental), CancellationToken.None);

        Assert.Equal(CrawlFakes.TestSite.MaxPages, _fakes.Queue.Published.Count);
        Assert.DoesNotContain(_fakes.Queue.Published, m => m.Url.Contains("elsewhere", StringComparison.Ordinal));
    }
}
