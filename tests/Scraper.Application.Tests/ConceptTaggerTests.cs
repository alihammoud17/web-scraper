using Scraper.Application.Content;
using Scraper.Domain.Content;

namespace Scraper.Application.Tests;

public class ConceptTaggerTests
{
    [Fact]
    public void Tools_are_found_as_whole_words_in_title_paragraphs_lists_and_tables()
    {
        var concepts = ConceptTagger.Tag(
            "Deploying to Kubernetes",
            [
                ContentBlock.Paragraph("Build the image with docker and push it."),
                ContentBlock.List(["Store secrets as Credentials", "Use a Helm chart"], ordered: false),
                new TableBlock("Tools", ["Tool", "Use"], [["Maven", "build"], ["k8s", "deploy"]]),
            ]);

        Assert.Equal(["credentials", "docker", "helm", "kubernetes", "maven"], concepts);
    }

    [Theory]
    [InlineData("Count every digit")]       // "git" inside a word
    [InlineData("Use the GitHub plugin")]   // GitHub is its own concept, not git
    [InlineData("An agentless setup")]      // "agent" inside a word
    public void A_tool_inside_another_word_is_not_a_match(string text)
    {
        var concepts = ConceptTagger.Tag(null, [ContentBlock.Paragraph(text)]);

        Assert.DoesNotContain("git", concepts);
        Assert.DoesNotContain("agent", concepts);
    }

    [Fact]
    public void Plugin_ids_become_plugin_concepts_and_the_result_is_sorted_and_unique()
    {
        var concepts = ConceptTagger.Tag("Git and git", [ContentBlock.Paragraph("Git again.")], ["workflow-aggregator", "Git", "workflow-aggregator", "bad id!"]);

        Assert.Equal(["git", "plugin:git", "plugin:workflow-aggregator"], concepts);
    }

    [Fact]
    public void Concepts_do_not_change_the_content_hash()
    {
        var content = new DocumentContent("Using a Jenkinsfile", null, null, new TestSiteFields(), [ContentBlock.Paragraph("Build with Maven.")]);
        var withConcepts = DocumentVersion.Create(Guid.CreateVersion7(), 1, content, DateTimeOffset.UnixEpoch, ["maven"]);
        var withMoreConcepts = DocumentVersion.Create(Guid.CreateVersion7(), 1, content, DateTimeOffset.UnixEpoch, ["maven", "plugin:x"]);

        Assert.Equal(withConcepts.ContentHash, withMoreConcepts.ContentHash);
    }
}
