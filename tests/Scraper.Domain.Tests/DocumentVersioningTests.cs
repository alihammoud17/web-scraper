using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Domain.Tests;

public class DocumentVersioningTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_version_keeps_its_number_hash_and_block_order()
    {
        var document = Document.Create(Guid.CreateVersion7(), DocumentKind.Page, T0);
        var content = Content("First text.");

        var version = DocumentVersion.Create(document.Id, 1, content, T0);

        Assert.Equal(1, version.VersionNumber);
        Assert.Equal(content.ComputeHash(), version.ContentHash);
        Assert.Equal([0, 1], version.Blocks.Select(b => b.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Version_numbers_start_at_one(int number)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentVersion.Create(Guid.CreateVersion7(), number, Content("Text."), T0));
    }

    [Fact]
    public void The_newest_fetch_sets_the_current_version()
    {
        var document = Document.Create(Guid.CreateVersion7(), DocumentKind.Page, T0);
        var v1 = DocumentVersion.Create(document.Id, 1, Content("First text."), T0);
        var v2 = DocumentVersion.Create(document.Id, 2, Content("Second text."), T0.AddMinutes(5));

        document.SetCurrentVersion(v1, T0);
        document.SetCurrentVersion(v2, T0.AddMinutes(5));

        Assert.Equal(v2.Id, document.CurrentVersionId);
        Assert.Equal(T0.AddMinutes(5), document.LastProcessedAt);
    }

    [Fact]
    public void An_older_fetch_that_commits_later_does_not_move_the_current_version_back()
    {
        var document = Document.Create(Guid.CreateVersion7(), DocumentKind.Page, T0);
        var v1 = DocumentVersion.Create(document.Id, 1, Content("First text."), T0);
        var v2 = DocumentVersion.Create(document.Id, 2, Content("Second text."), T0.AddMinutes(5));

        document.SetCurrentVersion(v2, T0.AddMinutes(5));
        document.SetCurrentVersion(v1, T0); // fetched earlier, lost the race

        Assert.Equal(v2.Id, document.CurrentVersionId);
        Assert.False(document.IsNewerOrSame(T0));
    }

    [Fact]
    public void A_revert_points_back_to_the_earlier_version()
    {
        var document = Document.Create(Guid.CreateVersion7(), DocumentKind.Page, T0);
        var a = DocumentVersion.Create(document.Id, 1, Content("Text A."), T0);
        var b = DocumentVersion.Create(document.Id, 2, Content("Text B."), T0.AddMinutes(1));

        document.SetCurrentVersion(a, T0);
        document.SetCurrentVersion(b, T0.AddMinutes(1));
        document.SetCurrentVersion(a, T0.AddMinutes(2)); // the content went back to A: no new version, A is current again

        Assert.Equal(a.Id, document.CurrentVersionId);
    }

    [Fact]
    public void A_version_of_another_document_is_refused()
    {
        var document = Document.Create(Guid.CreateVersion7(), DocumentKind.Page, T0);
        var foreign = DocumentVersion.Create(Guid.CreateVersion7(), 1, Content("Text."), T0);

        Assert.Throws<ArgumentException>(() => document.SetCurrentVersion(foreign, T0));
    }

    [Fact]
    public void A_rejection_keeps_its_reasons()
    {
        var rejection = DocumentRejection.Record(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "jenkins-community", NormalizedUrl.Create("https://community.jenkins.io/t/a-question/1"),
            ["missing category", "no post blocks"], "A question", T0);

        Assert.Equal(["missing category", "no post blocks"], rejection.Reasons);
        Assert.Equal("A question", rejection.Title);
    }

    [Fact]
    public void A_rejection_needs_a_reason()
    {
        Assert.Throws<ArgumentException>(() => Reject([]));
    }

    [Fact]
    public void A_rejection_reason_cannot_be_blank()
    {
        Assert.Throws<ArgumentException>(() => Reject(["missing title", " "]));
    }

    private static DocumentRejection Reject(string[] reasons) =>
        DocumentRejection.Record(Guid.CreateVersion7(), Guid.CreateVersion7(), "jenkins-community", NormalizedUrl.Create("https://community.jenkins.io/"), reasons, null, T0);

    [Fact]
    public void Test_site_documents_hash_on_title_and_blocks_only()
    {
        Assert.Empty(new TestSiteFields().CanonicalFields());
        Assert.Equal(Content("Same text.").ComputeHash(), Content("Same  text. ").ComputeHash());
        Assert.NotEqual(Content("Original content.").ComputeHash(), Content("Changed content.").ComputeHash());
    }

    private static DocumentContent Content(string text) =>
        new("Editable demo", null, new TestSiteFields(), [ContentBlock.Heading("Editable demo", 1), ContentBlock.Paragraph(text)]);
}
