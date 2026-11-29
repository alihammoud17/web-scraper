using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Tests;

public class DocumentValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private readonly DocumentValidator _validator = new();

    [Fact]
    public void A_complete_candidate_is_valid_and_hashed()
    {
        var valid = Assert.IsType<ValidationResult.Valid>(_validator.Validate(DocPage())).Document;

        Assert.Equal("jenkins-io", valid.SiteId);
        Assert.Equal(Now, valid.CapturedAt);
        Assert.Equal(valid.Content.ComputeHash(), valid.Hash);
        Assert.Equal("Using a Jenkinsfile", valid.Content.Title);
    }

    [Fact]
    public void Missing_common_fields_are_all_reported()
    {
        var candidate = DocPage() with { Title = " ", Blocks = [], CapturedAt = null };

        var reasons = Assert.IsType<ValidationResult.Invalid>(_validator.Validate(candidate)).Reasons;

        Assert.Contains("missing title", reasons);
        Assert.Contains("no content blocks", reasons);
        Assert.Contains("missing crawl time", reasons);
    }

    [Fact]
    public void A_title_over_300_characters_is_rejected()
    {
        var reasons = Assert.IsType<ValidationResult.Invalid>(_validator.Validate(DocPage() with { Title = new string('x', 301) })).Reasons;

        Assert.Equal(["title longer than 300 characters"], reasons);
    }

    [Fact]
    public void Site_fields_must_exist_and_belong_to_the_site()
    {
        Assert.Equal(["missing site fields"], Reasons(DocPage() with { SiteFields = null }));
        Assert.Equal(["site fields are for 'testsite', not 'jenkins-io'"], Reasons(DocPage() with { SiteFields = new TestSiteFields() }));
    }

    [Fact]
    public void Testsite_has_no_extra_required_fields()
    {
        var page = new DocumentCandidate(
            "testsite", NormalizedUrl.Create("http://testsite:8080/editable/a"), DocumentKind.Page, "Editable a", null,
            new TestSiteFields(), [ContentBlock.Paragraph("Original content.")], CapturedAt: Now);

        Assert.IsType<ValidationResult.Valid>(_validator.Validate(page));
    }

    [Fact]
    public void Test_site_fields_are_shared_by_the_local_test_site_aliases_only()
    {
        static DocumentCandidate Page(string site) => new(
            site, NormalizedUrl.Create("http://testsite-versions:8080/editable/a"), DocumentKind.Page, "Editable a", null,
            new TestSiteFields(), [ContentBlock.Paragraph("Text.")], CapturedAt: Now);

        Assert.IsType<ValidationResult.Valid>(_validator.Validate(Page("testsite-versions")));
        Assert.Equal(["site fields are for 'testsite', not 'jenkins-io'"], Reasons(Page("jenkins-io")));
    }

    [Fact]
    public void A_jenkins_blog_post_needs_a_publish_date_and_a_doc_page_does_not()
    {
        Assert.IsType<ValidationResult.Valid>(_validator.Validate(DocPage()));
        Assert.Equal(["missing publish date (blog post)"],
            Reasons(DocPage() with { Kind = DocumentKind.BlogPost, SiteFields = new JenkinsDocFields("blog", JenkinsPageKind.BlogPost, [], ["A. Author"]) }));
    }

    [Fact]
    public void A_forum_topic_needs_category_author_creation_date_and_post_blocks()
    {
        var topic = new DocumentCandidate(
            "jenkins-community", NormalizedUrl.Create("https://community.jenkins.io/t/x/1"), DocumentKind.ForumTopic, "A question", null,
            new ForumTopicFields(null, [], " ", null, null), [ContentBlock.Paragraph("Body without a post heading.")], CapturedAt: Now);

        Assert.Equal(["missing category", "missing author handle", "missing creation date", "no post blocks"], Reasons(topic));
    }

    [Fact]
    public void An_artifact_hub_package_needs_kind_repository_and_version()
    {
        var package = new DocumentCandidate(
            "artifacthub", NormalizedUrl.Create("https://artifacthub.io/packages/tekton-task/repo/maven"), DocumentKind.Package, "maven", null,
            new ArtifactHubPackageFields(null, null, null, "publisher", "Apache-2.0"), [ContentBlock.Paragraph("README.")], CapturedAt: Now);

        Assert.Equal(["missing package kind", "missing repository", "missing version"], Reasons(package));
    }

    [Fact]
    public void A_valid_document_gets_concepts_from_its_text_and_plugin_ids()
    {
        var page = DocPage() with
        {
            SiteFields = new JenkinsDocFields("book", JenkinsPageKind.Documentation, ["workflow-aggregator"], []),
            Blocks = [ContentBlock.Paragraph("Build with Maven inside a Docker agent.")],
            PluginIds = ["workflow-aggregator"],
        };

        var valid = Assert.IsType<ValidationResult.Valid>(_validator.Validate(page)).Document;

        Assert.Equal(["agent", "docker", "jenkinsfile", "maven", "plugin:workflow-aggregator"], valid.Concepts);
    }

    private IReadOnlyList<string> Reasons(DocumentCandidate candidate) =>
        Assert.IsType<ValidationResult.Invalid>(_validator.Validate(candidate)).Reasons;

    private static DocumentCandidate DocPage() => new(
        "jenkins-io", NormalizedUrl.Create("https://www.jenkins.io/doc/book/pipeline/jenkinsfile/"), DocumentKind.Documentation,
        "Using a Jenkinsfile", null, new JenkinsDocFields("book", JenkinsPageKind.Documentation, [], []),
        [ContentBlock.Heading("Using a Jenkinsfile", 1), ContentBlock.Paragraph("Creating a Jenkinsfile provides a number of benefits.")],
        CapturedAt: Now);
}
