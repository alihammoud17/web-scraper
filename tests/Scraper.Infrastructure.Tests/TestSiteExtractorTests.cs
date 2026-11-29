using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

public sealed class TestSiteExtractorTests
{
    // The exact markup TestSite serves for /editable/{id} (tools/Scraper.TestSite/Program.cs, Page helper).
    private const string Editable = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><title>Editable demo</title></head>
        <body>
          <h1>Editable demo</h1>
          <p>Changed content.</p><p>Version 2.</p>
        </body>
        </html>
        """;

    [Theory]
    [InlineData("testsite", "http://testsite:8080/editable/demo")]
    [InlineData("testsite-versions", "http://testsite-versions:8080/editable/demo")]
    public void An_editable_page_is_a_valid_document_for_each_local_test_site(string siteId, string url)
    {
        var result = new TestSiteExtractor(new AngleSharpHtmlCleaner(), siteId).Extract(Editable, NormalizedUrl.Create(url));
        var candidate = Assert.IsType<ExtractionResult.Extracted>(result).Candidate;

        Assert.Equal(siteId, candidate.SiteId);
        Assert.Equal("Editable demo", candidate.Title);
        Assert.Equal(DocumentKind.Page, candidate.Kind);
        Assert.Equal(["Editable demo", "Changed content.", "Version 2."], candidate.Blocks.Cast<ContentBlock>().Select(b => b.Text));
        Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch }));
    }

    [Theory]
    [InlineData("http://testsite:8080/pages/1")]
    [InlineData("http://testsite:8080/tree/0")]
    [InlineData("http://testsite:8080/")]
    public void Other_test_site_pages_are_not_documents(string url)
    {
        Assert.IsType<ExtractionResult.NotADocument>(new TestSiteExtractor(new AngleSharpHtmlCleaner(), "testsite").Extract(Editable, NormalizedUrl.Create(url)));
    }

    [Fact]
    public void Only_local_test_sites_can_use_it()
    {
        Assert.Throws<ArgumentException>(() => new TestSiteExtractor(new AngleSharpHtmlCleaner(), "jenkins-io"));
    }
}
