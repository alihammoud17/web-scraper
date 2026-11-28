using Scraper.Application.Content;
using Scraper.Application.Crawling;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Tests;

/// <summary>Content processing inside ProcessCrawlTask: what lands in the completion that the store commits.</summary>
public class ProcessCrawlTaskContentTests
{
    private readonly CrawlFakes _fakes = new();
    private readonly FakeContentExtractor _extractor = new();

    public ProcessCrawlTaskContentTests() => _fakes.ContentExtractors.Add(_extractor);

    [Fact]
    public async Task A_valid_page_is_committed_as_a_document_with_the_fetch_time()
    {
        var disposition = await Process();

        Assert.Same(TaskDisposition.Ack, disposition);
        var document = Assert.IsType<TaskContent.Document>(_fakes.Store.Completed!.Content).Valid;
        Assert.Equal("Editable a", document.Content.Title);
        Assert.Equal(_fakes.Store.Completed.At, document.CapturedAt);
        Assert.Equal(["start", "fetch", "commit", "mark-seen", "publish:0", "complete-job"], _fakes.Events); // content is part of the commit
    }

    [Fact]
    public async Task An_invalid_candidate_is_committed_as_a_rejection_with_its_reasons()
    {
        _extractor.Next = (_, url) => new ExtractionResult.Extracted(Candidate(url) with { Blocks = [] });

        await Process();

        var rejected = Assert.IsType<TaskContent.Rejected>(_fakes.Store.Completed!.Content);
        Assert.Equal(["no content blocks"], rejected.Reasons);
        Assert.Equal("Editable a", rejected.Title);
    }

    [Fact]
    public async Task An_extractor_exception_becomes_a_rejection_and_the_task_still_succeeds()
    {
        _extractor.Next = (_, _) => throw new FormatException("bad price '1,0,0'");

        var disposition = await Process();

        Assert.Same(TaskDisposition.Ack, disposition);
        var rejected = Assert.IsType<TaskContent.Rejected>(_fakes.Store.Completed!.Content);
        Assert.Equal(["extractor error: FormatException: bad price '1,0,0'"], rejected.Reasons);
        Assert.Equal(TaskOutcome.Succeeded, _fakes.Store.Completed.Outcome);
    }

    [Fact]
    public async Task A_failed_extraction_is_a_rejection()
    {
        _extractor.Next = (_, _) => new ExtractionResult.Failed("unparseable lap time");

        await Process();

        Assert.Equal(["unparseable lap time"], Assert.IsType<TaskContent.Rejected>(_fakes.Store.Completed!.Content).Reasons);
    }

    [Fact]
    public async Task A_listing_page_has_no_content()
    {
        _extractor.Next = (_, _) => new ExtractionResult.NotADocument();

        await Process();

        Assert.IsType<TaskContent.None>(_fakes.Store.Completed!.Content);
    }

    [Theory]
    [InlineData(304)]
    [InlineData(404)]
    [InlineData(410)]
    public async Task Not_modified_and_removed_pages_are_not_extracted(int status)
    {
        _fakes.Fetcher.Next = CrawlFakes.Html("<p>gone</p>", status);

        await Process();

        Assert.IsType<TaskContent.None>(_fakes.Store.Completed!.Content);
        Assert.Equal(0, _extractor.Calls);
    }

    [Fact]
    public async Task A_redirect_is_not_extracted()
    {
        _fakes.Fetcher.Next = CrawlFakes.Html("", 301, location: "http://testsite:8080/editable/b");

        await Process();

        Assert.IsType<TaskContent.None>(_fakes.Store.Completed!.Content);
        Assert.Equal(0, _extractor.Calls);
    }

    [Fact]
    public async Task A_non_html_body_is_not_extracted()
    {
        _fakes.Fetcher.Next = CrawlFakes.Html("{}") with { Headers = new Dictionary<string, string> { ["content-type"] = "application/json" } };

        await Process();

        Assert.IsType<TaskContent.None>(_fakes.Store.Completed!.Content);
        Assert.Equal(0, _extractor.Calls);
    }

    [Fact]
    public async Task A_site_without_an_extractor_has_no_content()
    {
        _fakes.ContentExtractors.Clear();

        await Process();

        Assert.IsType<TaskContent.None>(_fakes.Store.Completed!.Content);
    }

    private Task<TaskDisposition> Process() =>
        _fakes.Processor().HandleAsync(CrawlFakes.Message("http://testsite:8080/editable/a"), CancellationToken.None);

    private static DocumentCandidate Candidate(NormalizedUrl url) => new(
        "testsite", url, DocumentKind.Page, "Editable a", null, null, new TestSiteFields(), [ContentBlock.Paragraph("Original content.")]);

    private sealed class FakeContentExtractor : IContentExtractor
    {
        public string SiteId => "testsite";

        public int Calls { get; private set; }

        public Func<string, NormalizedUrl, ExtractionResult> Next { get; set; } = (_, url) => new ExtractionResult.Extracted(Candidate(url));

        public ExtractionResult Extract(string html, NormalizedUrl url)
        {
            Calls++;
            return Next(html, url);
        }
    }
}
