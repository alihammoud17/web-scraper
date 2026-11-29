using System.Globalization;
using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

public sealed class JenkinsIoExtractorTests
{
    private const string Jenkinsfile = "https://www.jenkins.io/doc/book/pipeline/jenkinsfile/";
    private const string Syntax = "https://www.jenkins.io/doc/book/pipeline/syntax/";
    private const string Steps = "https://www.jenkins.io/doc/pipeline/steps/workflow-basic-steps/";
    private const string Post = "https://www.jenkins.io/blog/2026/11/27/plugin_month_november/";
    private readonly JenkinsIoExtractor _extractor = new(new AngleSharpHtmlCleaner());

    [Fact]
    public void A_book_page_gives_its_title_section_kind_and_plugins()
    {
        var candidate = Extract("book-jenkinsfile.html", Jenkinsfile);
        var fields = Assert.IsType<JenkinsDocFields>(candidate.SiteFields);

        Assert.Equal("Using a Jenkinsfile", candidate.Title);
        Assert.Equal(DocumentKind.Documentation, candidate.Kind);
        Assert.Equal(("book", JenkinsPageKind.Documentation), (fields.Section, fields.PageKind));
        Assert.Equal(["junit"], fields.Plugins);
        Assert.Equal(fields.Plugins, candidate.PluginIds);
        Assert.Empty(fields.Authors);
        Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch }));
    }

    [Fact]
    public void Jenkinsfile_examples_become_code_blocks_and_admonitions_and_callouts_are_not_tables()
    {
        var blocks = Extract("book-jenkinsfile.html", Jenkinsfile).Blocks;
        var code = blocks.OfType<ContentBlock>().Where(b => b.Kind == ContentBlockKind.Code).ToList();

        Assert.Contains(code, c => c.CodeLanguage == "groovy" && c.Text!.StartsWith("pipeline {", StringComparison.Ordinal));
        Assert.Contains(blocks.OfType<ContentBlock>(), b => b.Text is "Note:" or "Tip:" or "Warning:"); // admonition labels
        Assert.True(blocks.OfType<TableBlock>().Count() <= 1, "admonitions and code callouts must not become tables");
        Assert.DoesNotContain(blocks.OfType<ContentBlock>(), b => b.Text == "Table of Contents");
        Assert.DoesNotContain(blocks.OfType<ContentBlock>(), b => b.Text?.Contains("⇐", StringComparison.Ordinal) == true); // prev/up/next links
    }

    [Fact]
    public void Syntax_tables_are_kept_as_rows_and_columns()
    {
        var tables = Extract("book-syntax.html", Syntax).Blocks.OfType<TableBlock>().ToList();

        Assert.True(tables.Count >= 20, $"{tables.Count} tables");
        Assert.Contains(tables, t => t.Rows.Any(r => r.SequenceEqual(["Required", "Yes"])) && t.Rows.Any(r => r[0] == "Allowed"));
        var cron = tables.Single(t => t.Header.SequenceEqual(["MINUTE", "HOUR", "DOM", "MONTH", "DOW"]));
        Assert.Equal(5, cron.Rows[0].Count);
        Assert.Contains(tables, t => t.Caption == "Available Options" && t.Rows.Any(r => r[0] == "buildDiscarder"));
    }

    [Fact]
    public void A_steps_reference_page_takes_its_title_from_the_h2()
    {
        var candidate = Extract("steps-workflow-basic-steps.html", Steps);
        var fields = Assert.IsType<JenkinsDocFields>(candidate.SiteFields);

        Assert.Equal("Pipeline: Basic Steps", candidate.Title);
        Assert.Equal(("pipeline", JenkinsPageKind.StepsReference), (fields.Section, fields.PageKind));
        Assert.Equal(["workflow-basic-steps"], fields.Plugins);
        Assert.Contains(candidate.Blocks.OfType<ContentBlock>(), b => b.Kind == ContentBlockKind.Heading && b.Text!.StartsWith("catchError", StringComparison.Ordinal));
    }

    [Fact]
    public void A_blog_post_gives_its_authors_date_and_body()
    {
        var candidate = Extract("blog-post.html", Post);
        var fields = Assert.IsType<JenkinsDocFields>(candidate.SiteFields);

        Assert.Equal("Plugin of the Month – November 2026: Entra ID Plugin", candidate.Title);
        Assert.Equal(DocumentKind.BlogPost, candidate.Kind);
        Assert.Equal(new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero), candidate.PublishedAt);
        Assert.Equal(["Stefan Spieker"], fields.Authors);
        Assert.Equal(("blog", JenkinsPageKind.BlogPost), (fields.Section, fields.PageKind));
        Assert.Contains("azure-ad", fields.Plugins);
        Assert.DoesNotContain(candidate.Blocks.OfType<ContentBlock>(), b => b.Text?.Contains("Share", StringComparison.Ordinal) == true && b.Text.Length < 10);
        Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch }));
    }

    [Theory]
    [InlineData("https://www.jenkins.io/blog/")]
    [InlineData("https://www.jenkins.io/blog/page/2.html")]
    [InlineData("https://www.jenkins.io/blog/authors/stefan_spieker/")]
    [InlineData("https://www.jenkins.io/download/")]
    public void Blog_listings_author_pages_and_other_pages_are_not_documents(string url)
    {
        Assert.IsType<ExtractionResult.NotADocument>(_extractor.Extract(FixtureFiles.Read("jenkins-io", "blog-index.html"), NormalizedUrl.Create(url)));
    }

    [Fact]
    public void A_page_without_its_content_element_fails()
    {
        Assert.Equal("no documentation content element",
            Assert.IsType<ExtractionResult.Failed>(_extractor.Extract("<html><body><p>x</p></body></html>", NormalizedUrl.Create(Jenkinsfile))).Reason);
    }

    /// <summary>Static check: everything read from the page is in its raw HTTP response (no browser involved).</summary>
    [Theory]
    [InlineData("book-jenkinsfile.html", Jenkinsfile)]
    [InlineData("book-syntax.html", Syntax)]
    [InlineData("steps-workflow-basic-steps.html", Steps)]
    [InlineData("blog-post.html", Post)]
    public void Every_extracted_value_is_in_the_raw_response(string file, string url)
    {
        var raw = FixtureFiles.Read("jenkins-io", file);
        var candidate = Extract(file, url);
        var fields = Assert.IsType<JenkinsDocFields>(candidate.SiteFields);

        FixtureFiles.AssertInRawMarkup(raw, candidate.Title, "title");
        foreach (var author in fields.Authors)
        {
            FixtureFiles.AssertInRawMarkup(raw, author, "author");
        }
        FixtureFiles.AssertInRawMarkup(raw, candidate.PublishedAt?.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture), "publish date");
        foreach (var plugin in fields.Plugins)
        {
            FixtureFiles.AssertInRawResponse(raw, "plugins.jenkins.io/" + plugin, "plugin link"); // an href, not text
        }
        foreach (var table in candidate.Blocks.OfType<TableBlock>())
        {
            foreach (var cell in table.Header.Concat(table.Rows.SelectMany(r => r)))
            {
                FixtureFiles.AssertInRawMarkup(raw, cell, $"table cell ({table.Caption})");
            }
        }
        foreach (var code in candidate.Blocks.OfType<ContentBlock>().Where(b => b.Kind == ContentBlockKind.Code))
        {
            FixtureFiles.AssertInRawMarkup(raw, code.Text, "code block");
        }
    }

    private DocumentCandidate Extract(string file, string url) =>
        Assert.IsType<ExtractionResult.Extracted>(_extractor.Extract(FixtureFiles.Read("jenkins-io", file), NormalizedUrl.Create(url))).Candidate;
}
