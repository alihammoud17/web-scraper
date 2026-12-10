using Scraper.Application.Content.Chunking;
using Scraper.Domain.Content;
using static Scraper.Application.Tests.ChunkTestData;

namespace Scraper.Application.Tests;

public sealed class StructureChunkerTests
{
    [Fact]
    public void Small_sections_merge_under_their_common_path_and_a_section_of_300_tokens_or_more_stays_alone()
    {
        var version = Version("Guide",
            ContentBlock.Heading("Guide", 1),
            ContentBlock.Heading("A", 2), ContentBlock.Paragraph(Sentences(400, "Alpha")),
            ContentBlock.Heading("B", 2), ContentBlock.Paragraph(Sentences(400, "Beta")),
            ContentBlock.Heading("C", 2), ContentBlock.Paragraph(Sentences(1900, "Gamma")),
            ContentBlock.Heading("D", 2), ContentBlock.Paragraph("Delta is short."));

        var chunks = StructureChunker.Split(version, "testsite", Url);

        Assert.Equal(3, chunks.Count);
        Assert.Equal(["Guide"], chunks[0].HeadingPath);
        Assert.Contains("## A", chunks[0].Text, StringComparison.Ordinal);
        Assert.Contains("## B", chunks[0].Text, StringComparison.Ordinal); // the merged sections' headings stay in the text
        Assert.Equal(["Guide", "C"], chunks[1].HeadingPath);
        Assert.InRange(chunks[1].TokenCount, ChunkText.MinTokens, ChunkText.MaxTokens);
        Assert.Equal(["Guide", "D"], chunks[2].HeadingPath);
        Assert.Equal([0, 1, 2], chunks.Select(c => c.Ordinal));
        Assert.All(chunks, c => Assert.Equal(ChunkerKind.Structure, c.Chunker));
    }

    [Fact]
    public void A_section_over_the_limit_is_split_between_blocks_and_every_piece_keeps_its_path()
    {
        var paragraphs = new[] { Sentences(1000, "One"), Sentences(1000, "Two"), Sentences(1000, "Three") };
        var version = Version("Guide", [ContentBlock.Heading("Big", 2), .. paragraphs.Select(ContentBlock.Paragraph)]);

        var chunks = StructureChunker.Split(version, "testsite", Url);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, c => Assert.Equal(["Big"], c.HeadingPath));
        Assert.All(chunks, c => Assert.True(c.TokenCount <= ChunkText.MaxTokens));
        Assert.All(paragraphs, p => Assert.Contains(chunks, c => c.Text.Contains(p, StringComparison.Ordinal))); // split between blocks only
    }

    [Fact]
    public void A_paragraph_over_the_limit_is_split_between_sentences()
    {
        var paragraph = Sentences(6000);
        var chunks = StructureChunker.Split(Version("Guide", ContentBlock.Paragraph(paragraph)), "testsite", Url);

        Assert.True(chunks.Count >= 3);
        Assert.All(chunks, c => Assert.EndsWith(".", c.Text, StringComparison.Ordinal));
        Assert.All(chunks, c => Assert.True(c.TokenCount <= ChunkText.MaxTokens));
        Assert.Equal(paragraph, string.Join(" ", chunks.Select(c => c.Text)));
    }

    [Fact]
    public void A_long_table_is_split_between_rows_and_every_piece_repeats_the_caption_and_header_row()
    {
        var table = Table(200);
        var chunks = StructureChunker.Split(Version("Steps reference", table), "testsite", Url);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, c => Assert.StartsWith("Steps\n" + HeaderLine + "\n", c.Text, StringComparison.Ordinal));
        Assert.All(chunks, c => Assert.True(c.TokenCount <= ChunkText.MaxTokens));
        // Every row exactly once, whole and in order: nothing lost, nothing split.
        var rows = chunks.SelectMany(c => c.Text.Split('\n').Skip(2)).ToList();
        Assert.Equal(RowLines(table), rows);
    }

    [Fact]
    public void Email_addresses_are_masked_in_paragraphs_list_items_headings_and_the_heading_path()
    {
        var version = Version("Contacts",
            ContentBlock.Heading("Write to ops@example.net", 2),
            ContentBlock.Paragraph("Ask jane.doe@example.org for access."),
            ContentBlock.List(["admin@ci.example.com", "nobody"], ordered: false));

        var chunk = Assert.Single(StructureChunker.Split(version, "testsite", Url));

        Assert.Equal(["Write to [email]"], chunk.HeadingPath);
        Assert.Equal("Contacts › Write to [email]\n\n## Write to [email]\n\nAsk [email] for access.\n\n- [email]\n- nobody", chunk.EmbedText);
        Assert.Equal(ChunkText.EstimateTokens(chunk.EmbedText), chunk.TokenCount);
    }

    [Fact]
    public void The_embedding_input_is_title_and_heading_path_without_a_first_heading_that_repeats_the_title()
    {
        var version = Version("Pipeline Syntax", ContentBlock.Heading("Pipeline Syntax", 1), ContentBlock.Heading("agent", 2), ContentBlock.Paragraph("Where it runs."));

        var chunk = Assert.Single(StructureChunker.Split(version, "testsite", Url));

        Assert.Equal(["Pipeline Syntax"], chunk.HeadingPath);
        Assert.StartsWith("Pipeline Syntax\n\n# Pipeline Syntax\n\n## agent\n\nWhere it runs.", chunk.EmbedText, StringComparison.Ordinal);
        Assert.Equal(ContentHash.Compute(chunk.EmbedText), chunk.ContentHash);
    }

    [Fact]
    public void A_forum_topic_moves_post_handles_to_metadata_and_masks_mentions_of_its_authors()
    {
        var fields = new ForumTopicFields("Using Jenkins", [], "alice", DateTimeOffset.UnixEpoch, 2);
        var content = new DocumentContent("Agent offline", DateTimeOffset.UnixEpoch, fields,
        [
            ContentBlock.Heading(ForumTopicFields.PostHeading(1, "alice", new DateTimeOffset(2026, 11, 5, 0, 0, 0, TimeSpan.Zero), accepted: false), 3),
            ContentBlock.Paragraph("My agent is offline."),
            ContentBlock.Heading(ForumTopicFields.PostHeading(2, "bob.smith", new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero), accepted: true), 3),
            ContentBlock.Paragraph("@alice restart it; @carol knows more. Thanks @bob.smith. Not @alice.b or @alicex."),
        ]);
        var version = DocumentVersion.Create(Guid.CreateVersion7(), 1, content, DateTimeOffset.UnixEpoch);

        var chunk = Assert.Single(StructureChunker.Split(version, "jenkins-community", Url));

        Assert.Equal(["alice", "bob.smith"], chunk.AuthorHandles);
        Assert.Equal("### #1 · 2026-11-05\n\nMy agent is offline.\n\n### #2 · 2026-11-06 · accepted answer\n\n@user restart it; @carol knows more. Thanks @user. Not @alice.b or @alicex.", chunk.Text);
        Assert.DoesNotContain("@alice ", chunk.EmbedText, StringComparison.Ordinal);
        Assert.DoesNotContain("bob.smith", chunk.EmbedText, StringComparison.Ordinal);
    }

    [Fact]
    public void Chunking_the_same_version_twice_gives_the_same_chunks()
    {
        var version = Version("Guide", ContentBlock.Heading("A", 2), ContentBlock.Paragraph(Sentences(5000)), Table(50), ContentBlock.Code("echo hi\nsh 'make'", "groovy"));

        var first = DocumentChunks.Create(version, "testsite", Url);
        var second = DocumentChunks.Create(version, "testsite", Url);

        Assert.Equal(first.Select(c => (c.Chunker, c.Ordinal, c.ContentHash)), second.Select(c => (c.Chunker, c.Ordinal, c.ContentHash)));
        Assert.Contains(first, c => c.Chunker == ChunkerKind.Structure);
        Assert.Contains(first, c => c.Chunker == ChunkerKind.SentenceWindow);
    }
}
