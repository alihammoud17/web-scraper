using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

public sealed class JenkinsCommunityExtractorTests
{
    private const string Replies = "https://community.jenkins.io/t/upgrade-jenkins-from-v2-426-3-to-newer-version-plugins-update/37561";
    private const string Accepted = "https://community.jenkins.io/t/new-maven-version-3-10-2-not-showing-up-for-maven-tooling/37742";
    private readonly JenkinsCommunityExtractor _extractor = new(new AngleSharpHtmlCleaner());

    [Fact]
    public void A_topic_gives_title_category_tags_author_and_creation_date()
    {
        var candidate = Extract("topic-replies.html", Replies);
        var fields = Assert.IsType<ForumTopicFields>(candidate.SiteFields);

        Assert.Equal("Upgrade Jenkins from v2.426.3 to newer version - Plugins update", candidate.Title);
        Assert.Equal(DocumentKind.ForumTopic, candidate.Kind);
        Assert.Equal("Ask a question", fields.Category); // the most specific breadcrumb: Using Jenkins › Ask a question
        Assert.Equal(["question"], fields.Tags);
        Assert.Equal("doer.map8h", fields.AuthorHandle);
        Assert.Equal(new DateTimeOffset(2026, 11, 5, 3, 42, 28, TimeSpan.Zero), fields.CreatedAt);
        Assert.Equal(fields.CreatedAt, candidate.PublishedAt);
        Assert.Null(fields.AcceptedAnswerPost);
        Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch }));
    }

    [Fact]
    public void Each_post_is_a_heading_with_number_handle_and_date_followed_by_its_body()
    {
        var blocks = Extract("topic-replies.html", Replies).Blocks.OfType<ContentBlock>().ToList();
        var headings = blocks.Where(b => b.Kind == ContentBlockKind.Heading).Select(b => b.Text!).ToList();

        Assert.Equal("#1 · doer.map8h · 2026-11-05", headings[0]);
        Assert.StartsWith("#2 · Mradul_Sharma · ", headings[1], StringComparison.Ordinal);
        Assert.Equal(4, headings.Count);
        Assert.Equal("Hi all,", blocks[1].Text);
    }

    [Fact]
    public void The_accepted_answer_is_marked_and_related_topics_tags_are_not_the_topics_own()
    {
        var candidate = Extract("topic-accepted.html", Accepted);
        var fields = Assert.IsType<ForumTopicFields>(candidate.SiteFields);

        Assert.Equal(2, fields.AcceptedAnswerPost);
        Assert.EndsWith("· accepted answer", candidate.Blocks.OfType<ContentBlock>().Where(b => b.Kind == ContentBlockKind.Heading).ElementAt(1).Text, StringComparison.Ordinal);
        Assert.Equal("Using Jenkins", fields.Category);
        Assert.Empty(fields.Tags); // this topic has no tags; the tag links on the page ("question", "pipeline") belong to related topics
    }

    [Fact]
    public void The_related_topics_table_navigation_and_user_links_never_reach_a_block()
    {
        var candidate = Extract("topic-accepted.html", Accepted);
        var text = string.Join("\n", candidate.Blocks.Select(b => b switch { ContentBlock c => c.Text ?? string.Join(" ", c.ListItems ?? []), TableBlock t => string.Join(" ", t.Rows.SelectMany(r => r)), _ => "" }));

        Assert.DoesNotContain(candidate.Blocks, b => b is TableBlock t && t.Header.Contains("Views"));
        Assert.DoesNotContain("Related topics", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Error auto installing maven tool", text, StringComparison.OrdinalIgnoreCase); // a related topic's title
        Assert.DoesNotContain("/u/", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Likes_and_replies_are_metrics_and_views_stay_empty()
    {
        Assert.Equal(new ContentMetrics(null, Likes: 1, Views: null, Replies: 3), Extract("topic-accepted.html", Accepted).Metrics);
    }

    [Fact]
    public void Changed_like_counts_do_not_change_the_hash_but_a_new_reply_does()
    {
        var original = Extract("topic-accepted.html", Accepted);
        var liked = Extract("topic-accepted-likes-changed.html", Accepted);
        var replied = Extract("topic-accepted-reply-added.html", Accepted);

        Assert.Equal(7, liked.Metrics!.Likes);
        Assert.Equal(Hash(original), Hash(liked));
        Assert.NotEqual(Hash(original), Hash(replied));
        Assert.Contains(replied.Blocks.OfType<ContentBlock>(), b => b.Text == "#5 · synthetic_reply · 2026-11-29");
    }

    [Theory]
    [InlineData("https://community.jenkins.io/latest")]
    [InlineData("https://community.jenkins.io/latest?no_definitions=true&page=2")]
    [InlineData("https://community.jenkins.io/c/using-jenkins/support/8")]
    [InlineData("https://community.jenkins.io/t/some-topic/37561.md")]
    public void Listings_and_alternates_are_not_documents(string url)
    {
        Assert.IsType<ExtractionResult.NotADocument>(_extractor.Extract(FixtureFiles.Read("jenkins-community", "listing-latest.html"), NormalizedUrl.Create(url)));
    }

    [Fact]
    public void A_topic_page_without_crawler_posts_fails()
    {
        Assert.StartsWith("no posts", Assert.IsType<ExtractionResult.Failed>(
            _extractor.Extract("<html><body><div id='app'></div></body></html>", NormalizedUrl.Create(Replies))).Reason, StringComparison.Ordinal);
    }

    /// <summary>Static check: everything read from the page is in its raw HTTP response (no browser involved).</summary>
    [Theory]
    [InlineData("topic-replies.html", Replies)]
    [InlineData("topic-accepted.html", Accepted)]
    public void Every_extracted_value_is_in_the_raw_response(string file, string url)
    {
        var raw = FixtureFiles.Read("jenkins-community", file);
        var candidate = Extract(file, url);
        var fields = Assert.IsType<ForumTopicFields>(candidate.SiteFields);

        FixtureFiles.AssertInRawMarkup(raw, candidate.Title, "title");
        FixtureFiles.AssertInRawMarkup(raw, fields.Category, "category");
        if (fields.Tags.Count > 0)
        {
            FixtureFiles.AssertInRawResponse(raw, $"itemprop='keywords' content='{string.Join(",", fields.Tags)}'", "tags"); // an attribute
        }
        FixtureFiles.AssertInRawMarkup(raw, fields.AuthorHandle, "author handle");
        FixtureFiles.AssertInRawResponse(raw, $"datetime='{fields.CreatedAt:yyyy-MM-ddTHH:mm:ss}Z'", "creation date"); // an attribute
        FixtureFiles.AssertInRawResponse(raw, $"itemprop='answerCount' content='{candidate.Metrics!.Replies}'", "reply count");
        foreach (var paragraph in candidate.Blocks.OfType<ContentBlock>().Where(b => b.Kind == ContentBlockKind.Paragraph))
        {
            FixtureFiles.AssertInRawMarkup(raw, paragraph.Text, "post paragraph");
        }
    }

    private DocumentCandidate Extract(string file, string url) =>
        Assert.IsType<ExtractionResult.Extracted>(_extractor.Extract(FixtureFiles.Read("jenkins-community", file), NormalizedUrl.Create(url))).Candidate;

    private static ContentHash Hash(DocumentCandidate c) => new DocumentContent(c.Title!, null, c.PublishedAt, c.SiteFields!, c.Blocks).ComputeHash();
}
