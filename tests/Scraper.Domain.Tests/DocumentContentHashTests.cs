using Scraper.Domain.Content;

namespace Scraper.Domain.Tests;

public class DocumentContentHashTests
{
    private static readonly JenkinsDocFields SyntaxFields = new("book", JenkinsPageKind.Documentation, ["pipeline-model-definition"], []);

    [Fact]
    public void Same_content_gives_the_same_hash()
    {
        Assert.Equal(Syntax().ComputeHash(), Syntax().ComputeHash());
    }

    [Fact]
    public void Whitespace_only_differences_give_the_same_hash()
    {
        var tidy = Syntax(title: "Pipeline Syntax", paragraph: "Declarative Pipeline presents a simplified syntax.");
        var messy = Syntax(title: "  Pipeline \n Syntax ", paragraph: "Declarative   Pipeline\tpresents a\r\nsimplified syntax.  ");

        Assert.Equal(tidy.ComputeHash(), messy.ComputeHash());
    }

    [Fact]
    public void Unicode_composition_differences_give_the_same_hash()
    {
        var composed = Syntax(paragraph: "Café");
        var decomposed = Syntax(paragraph: "Café");

        Assert.Equal(composed.ComputeHash(), decomposed.ComputeHash());
    }

    [Fact]
    public void Changing_the_block_order_changes_the_hash()
    {
        var heading = ContentBlock.Heading("Overview", 2);
        var paragraph = ContentBlock.Paragraph("Text");

        var a = new DocumentContent("Pipeline Syntax", null, SyntaxFields, [heading, paragraph]);
        var b = new DocumentContent("Pipeline Syntax", null, SyntaxFields, [paragraph, heading]);

        Assert.NotEqual(a.ComputeHash(), b.ComputeHash());
    }

    [Fact]
    public void Changing_a_table_cell_changes_the_hash()
    {
        var a = Syntax(table: Directive("Yes"));
        var b = Syntax(table: Directive("No"));

        Assert.NotEqual(a.ComputeHash(), b.ComputeHash());
    }

    [Fact]
    public void Changing_a_site_field_changes_the_hash()
    {
        var moved = SyntaxFields with { Section = "pipeline" };

        Assert.NotEqual(Syntax().ComputeHash(), Syntax(fields: moved).ComputeHash());
    }

    [Fact]
    public void Site_field_key_order_does_not_matter()
    {
        var forward = new DocumentContent("T", null, new OrderedFields(reverse: false), []);
        var reversed = new DocumentContent("T", null, new OrderedFields(reverse: true), []);

        Assert.Equal(forward.ComputeHash(), reversed.ComputeHash());
    }

    [Fact]
    public void List_item_order_matters()
    {
        var a = new DocumentContent("T", null, Topic(tags: ["pipeline", "question"]), []);
        var b = new DocumentContent("T", null, Topic(tags: ["question", "pipeline"]), []);

        Assert.NotEqual(a.ComputeHash(), b.ComputeHash());
    }

    [Fact]
    public void Null_and_empty_give_different_hashes()
    {
        var nullCategory = new DocumentContent("T", null, Topic(category: null), []);
        var emptyCategory = new DocumentContent("T", null, Topic(category: ""), []);

        Assert.NotEqual(nullCategory.ComputeHash(), emptyCategory.ComputeHash());
    }

    [Fact]
    public void Part_boundaries_cannot_be_confused()
    {
        var a = new DocumentContent("T", null, Topic(), [List("ab", "c")]);
        var b = new DocumentContent("T", null, Topic(), [List("a", "bc")]);

        Assert.NotEqual(a.ComputeHash(), b.ComputeHash());
    }

    [Fact]
    public void Metrics_do_not_affect_the_hash()
    {
        // Two crawls of the same forum topic: the content is identical, only the counters moved (ADR 0009).
        var documentId = Guid.CreateVersion7();
        var firstCrawl = new DocumentContent("A question", null, Topic(), [ContentBlock.Paragraph("Body")]);
        var secondCrawl = new DocumentContent("A question", null, Topic(), [ContentBlock.Paragraph("Body")]);
        var firstMetrics = MetricsSnapshot.Capture(documentId, Guid.CreateVersion7(), DateTimeOffset.UnixEpoch, 1, 120, 3, null);
        var secondMetrics = MetricsSnapshot.Capture(documentId, Guid.CreateVersion7(), DateTimeOffset.UnixEpoch.AddDays(1), 5, 410, 3, null);

        Assert.NotEqual(firstMetrics.Likes, secondMetrics.Likes);
        Assert.Equal(firstCrawl.ComputeHash(), secondCrawl.ComputeHash());
    }

    private static DocumentContent Syntax(
        string title = "Pipeline Syntax",
        string paragraph = "Declarative Pipeline presents a simplified syntax.",
        TableBlock? table = null,
        JenkinsDocFields? fields = null) =>
        new(title, null, fields ?? SyntaxFields,
            [ContentBlock.Heading("Overview", 2), ContentBlock.Paragraph(paragraph), table ?? Directive("Yes")]);

    private static TableBlock Directive(string required) =>
        new("agent", [], [["Required", required], ["Parameters", "Described below"]]);

    private static ForumTopicFields Topic(string? category = "Using Jenkins", IReadOnlyList<string>? tags = null) =>
        new(category, tags ?? [], "someone", DateTimeOffset.UnixEpoch, null);

    private static ContentBlock List(params string[] items) => ContentBlock.List(items, ordered: false);

    private sealed record OrderedFields(bool reverse) : SiteFields
    {
        public override string Site => "test";

        public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields()
        {
            KeyValuePair<string, string?>[] fields = [Field("a", "1"), Field("b", "2"), Field("c", null)];
            return reverse ? fields.Reverse() : fields;
        }
    }
}
