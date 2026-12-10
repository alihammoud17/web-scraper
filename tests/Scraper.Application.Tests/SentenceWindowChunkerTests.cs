using Scraper.Application.Content.Chunking;
using Scraper.Domain.Content;
using static Scraper.Application.Tests.ChunkTestData;

namespace Scraper.Application.Tests;

public sealed class SentenceWindowChunkerTests
{
    [Fact]
    public void Windows_of_five_sentences_overlap_by_two_and_cover_every_sentence()
    {
        var sentences = Enumerable.Range(1, 12).Select(i => $"Sentence {i}.").ToList();
        var version = Version("Guide", ContentBlock.Heading("Intro", 2), ContentBlock.Paragraph(string.Join(" ", sentences)));

        var chunks = SentenceWindowChunker.Split(version, "testsite", Url);

        Assert.Equal(
            ["Sentence 1. Sentence 2. Sentence 3. Sentence 4. Sentence 5.",
             "Sentence 4. Sentence 5. Sentence 6. Sentence 7. Sentence 8.",
             "Sentence 7. Sentence 8. Sentence 9. Sentence 10. Sentence 11.",
             "Sentence 10. Sentence 11. Sentence 12."],
            chunks.Select(c => c.Text));
        Assert.All(chunks, c => Assert.Equal(["Intro"], c.HeadingPath)); // headings are the path, not sentences
        Assert.All(chunks, c => Assert.Equal(ChunkerKind.SentenceWindow, c.Chunker));
    }

    [Fact]
    public void A_window_takes_the_heading_path_of_its_first_sentence()
    {
        var version = Version("Guide",
            ContentBlock.Heading("A", 2), ContentBlock.Paragraph("First. Second."),
            ContentBlock.Heading("B", 2), ContentBlock.List(["third", "fourth"], ordered: true));

        var chunks = SentenceWindowChunker.Split(version, "testsite", Url);

        Assert.Equal("First. Second.\n\n1. third\n2. fourth", Assert.Single(chunks).Text);
        Assert.Equal(["A"], chunks[0].HeadingPath);
    }

    [Fact]
    public void A_long_table_never_splits_a_row_and_each_window_repeats_the_caption_and_header_row()
    {
        var table = Table(200);
        var chunks = SentenceWindowChunker.Split(Version("Steps reference", table), "testsite", Url);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, c => Assert.StartsWith("Steps\n" + HeaderLine + "\n", c.Text, StringComparison.Ordinal));
        Assert.All(chunks, c => Assert.All(c.Text.Split('\n').Skip(2), line => Assert.Contains(line, RowLines(table))));
        Assert.Equal(RowLines(table), chunks.SelectMany(c => c.Text.Split('\n').Skip(2)).Distinct());
    }
}
