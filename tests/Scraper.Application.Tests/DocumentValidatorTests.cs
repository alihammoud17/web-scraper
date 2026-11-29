using Scraper.Application.Content;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Tests;

public class DocumentValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly GtaBoomFields AdderFields = new("Truffade", "Super", "Car", 1_000_000, 203.2m, null, 2, "AWD", "BASE GAME");
    private readonly DocumentValidator _validator = new();

    [Fact]
    public void A_complete_candidate_is_valid_and_hashed()
    {
        var valid = Assert.IsType<ValidationResult.Valid>(_validator.Validate(Adder())).Document;

        Assert.Equal("gtaboom", valid.SiteId);
        Assert.Equal(Now, valid.CapturedAt);
        Assert.Equal(valid.Content.ComputeHash(), valid.Hash);
        Assert.Equal("Truffade Adder", valid.Content.Title);
    }

    [Fact]
    public void Missing_common_fields_are_all_reported()
    {
        var candidate = Adder() with { Title = " ", Blocks = [], CapturedAt = null };

        var reasons = Assert.IsType<ValidationResult.Invalid>(_validator.Validate(candidate)).Reasons;

        Assert.Contains("missing title", reasons);
        Assert.Contains("no content blocks", reasons);
        Assert.Contains("missing crawl time", reasons);
    }

    [Fact]
    public void A_title_over_300_characters_is_rejected()
    {
        var reasons = Assert.IsType<ValidationResult.Invalid>(_validator.Validate(Adder() with { Title = new string('x', 301) })).Reasons;

        Assert.Equal(["title longer than 300 characters"], reasons);
    }

    [Fact]
    public void Site_fields_must_exist_and_belong_to_the_site()
    {
        Assert.Equal(["missing site fields"], Reasons(Adder() with { SiteFields = null }));
        Assert.Equal(["site fields are for 'testsite', not 'gtaboom'"], Reasons(Adder() with { SiteFields = new TestSiteFields() }));
    }

    [Fact]
    public void Gtaboom_needs_vehicle_name_class_and_a_table_but_not_a_manufacturer()
    {
        var candidate = Adder() with
        {
            VehicleName = null,
            SiteFields = AdderFields with { Manufacturer = null, VehicleClass = "" },
            Blocks = [ContentBlock.Heading("Truffade Adder", 1)],
        };

        Assert.Equal(["missing vehicle name", "missing vehicle class", "no table block (spec lists)"], Reasons(candidate));
    }

    [Fact]
    public void Gta5mods_needs_an_author_and_a_publish_date()
    {
        var mod = new DocumentCandidate(
            "gta5mods", NormalizedUrl.Create("https://www.gta5-mods.com/vehicles/some-mod"), DocumentKind.Mod, "Some Mod", "Some Mod", null,
            new Gta5ModsFields(null, "1.0", ["Car"], null, null), [ContentBlock.Paragraph("Description.")], CapturedAt: Now);

        Assert.Equal(["missing author", "missing publish date"], Reasons(mod));
    }

    [Fact]
    public void Testsite_has_no_extra_required_fields()
    {
        var page = new DocumentCandidate(
            "testsite", NormalizedUrl.Create("http://testsite:8080/editable/a"), DocumentKind.Page, "Editable a", null, null,
            new TestSiteFields(), [ContentBlock.Paragraph("Original content.")], CapturedAt: Now);

        Assert.IsType<ValidationResult.Valid>(_validator.Validate(page));
    }

    [Fact]
    public void Test_site_fields_are_shared_by_the_local_test_site_aliases_only()
    {
        static DocumentCandidate Page(string site) => new(
            site, NormalizedUrl.Create("http://testsite-versions:8080/editable/a"), DocumentKind.Page, "Editable a", null, null,
            new TestSiteFields(), [ContentBlock.Paragraph("Text.")], CapturedAt: Now);

        Assert.IsType<ValidationResult.Valid>(_validator.Validate(Page("testsite-versions")));
        Assert.Equal(["site fields are for 'testsite', not 'gtaboom'"], Reasons(Page("gtaboom")));
    }

    [Fact]
    public void A_jenkins_blog_post_needs_a_publish_date_and_a_doc_page_does_not()
    {
        static DocumentCandidate Page(JenkinsPageKind kind) => new(
            "jenkins-io", NormalizedUrl.Create("https://www.jenkins.io/doc/book/pipeline/jenkinsfile/"), DocumentKind.Documentation,
            "Using a Jenkinsfile", null, null, new JenkinsDocFields("book", kind, [], []), [ContentBlock.Paragraph("Text.")], CapturedAt: Now);

        Assert.IsType<ValidationResult.Valid>(_validator.Validate(Page(JenkinsPageKind.Documentation)));
        Assert.Equal(["missing publish date (blog post)"], Reasons(Page(JenkinsPageKind.BlogPost)));
    }

    [Fact]
    public void A_forum_topic_needs_category_author_creation_date_and_post_blocks()
    {
        var topic = new DocumentCandidate(
            "jenkins-community", NormalizedUrl.Create("https://community.jenkins.io/t/x/1"), DocumentKind.ForumTopic, "A question", null, null,
            new ForumTopicFields(null, [], " ", null, null), [ContentBlock.Paragraph("Body without a post heading.")], CapturedAt: Now);

        Assert.Equal(["missing category", "missing author handle", "missing creation date", "no post blocks"], Reasons(topic));
    }

    [Fact]
    public void An_artifact_hub_package_needs_kind_repository_and_version()
    {
        var package = new DocumentCandidate(
            "artifacthub", NormalizedUrl.Create("https://artifacthub.io/packages/tekton-task/repo/maven"), DocumentKind.Package, "maven", null, null,
            new ArtifactHubPackageFields(null, null, null, "publisher", "Apache-2.0"), [ContentBlock.Paragraph("README.")], CapturedAt: Now);

        Assert.Equal(["missing package kind", "missing repository", "missing version"], Reasons(package));
    }

    [Fact]
    public void A_valid_document_gets_concepts_from_its_text_and_plugin_ids()
    {
        var page = new DocumentCandidate(
            "jenkins-io", NormalizedUrl.Create("https://www.jenkins.io/doc/book/pipeline/jenkinsfile/"), DocumentKind.Documentation,
            "Using a Jenkinsfile", null, null, new JenkinsDocFields("book", JenkinsPageKind.Documentation, ["workflow-aggregator"], []),
            [ContentBlock.Paragraph("Build with Maven inside a Docker agent.")], CapturedAt: Now, PluginIds: ["workflow-aggregator"]);

        var valid = Assert.IsType<ValidationResult.Valid>(_validator.Validate(page)).Document;

        Assert.Equal(["agent", "docker", "jenkinsfile", "maven", "plugin:workflow-aggregator"], valid.Concepts);
    }

    private IReadOnlyList<string> Reasons(DocumentCandidate candidate) =>
        Assert.IsType<ValidationResult.Invalid>(_validator.Validate(candidate)).Reasons;

    private static DocumentCandidate Adder() => new(
        "gtaboom", NormalizedUrl.Create("https://www.gtaboom.com/vehicles/adder-80bd"), DocumentKind.Vehicle, "Truffade Adder", "Truffade Adder",
        null, AdderFields,
        [ContentBlock.Heading("Truffade Adder", 1), new TableBlock("Technical Specifications", ["Spec", "Value"], [["Manufacturer", "Truffade"]])],
        CapturedAt: Now);
}
