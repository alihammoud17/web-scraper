using System.Text.RegularExpressions;
using Scraper.Application.Content;
using Scraper.Application.Content.Chunking;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

/// <summary>Both chunkers on real fixtures (P16a): each fixture goes through its extractor and the validator, then is chunked.</summary>
public sealed partial class ChunkingFixtureTests
{
    private const string Syntax = "https://www.jenkins.io/doc/book/pipeline/syntax/";
    private const string Replies = "https://community.jenkins.io/t/upgrade-jenkins-from-v2-426-3-to-newer-version-plugins-update/37561";
    private const string Accepted = "https://community.jenkins.io/t/new-maven-version-3-10-2-not-showing-up-for-maven-tooling/37742";
    private const string Buildah = "https://artifacthub.io/packages/tekton-task/redhat-tekton-tasks/buildah";
    private static readonly AngleSharpHtmlCleaner Cleaner = new();

    [Fact]
    public void A_jenkins_io_page_with_tables_keeps_every_row_whole_with_its_header_and_stays_under_the_cap()
    {
        var (version, chunks) = Chunk(new JenkinsIoExtractor(Cleaner), "jenkins-io", "book-syntax.html", Syntax);
        var tables = version.Blocks.OfType<TableBlock>().Where(t => t.Rows.Count > 0).ToList();
        Assert.NotEmpty(tables);

        AssertUnderTheCap(chunks);
        foreach (var kind in Enum.GetValues<ChunkerKind>())
        {
            var texts = chunks.Where(c => c.Chunker == kind).Select(c => c.Text).ToList();
            foreach (var table in tables)
            {
                var header = Row(table.Header);
                foreach (var row in table.Rows.Select(Row))
                {
                    // The row is whole in some chunk, and wherever it appears, the table's header row comes before it.
                    var holding = texts.Where(t => t.Split('\n').Contains(row)).ToList();
                    Assert.True(holding.Count > 0, $"{kind}: row '{row}' is not whole in any chunk.");
                    if (table.Header.Count > 0)
                    {
                        Assert.All(holding, t => Assert.True(
                            t.IndexOf(header, StringComparison.Ordinal) is >= 0 and var at && at < t.IndexOf(row, StringComparison.Ordinal),
                            $"{kind}: row '{row}' has no header row before it."));
                    }
                }
            }
        }
        var structure = chunks.Where(c => c.Chunker == ChunkerKind.Structure).ToList();
        Assert.Contains(structure, c => c.HeadingPath.Count >= 2);
        Assert.All(structure, c => Assert.StartsWith("Pipeline Syntax", c.EmbedText, StringComparison.Ordinal));
        Assert.DoesNotContain(structure, c => c.EmbedText.StartsWith("Pipeline Syntax › Pipeline Syntax", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("topic-replies.html", Replies)]
    [InlineData("topic-accepted.html", Accepted)]
    public void A_forum_topic_keeps_author_handles_in_metadata_and_out_of_the_text(string file, string url)
    {
        var (version, chunks) = Chunk(new JenkinsCommunityExtractor(Cleaner), "jenkins-community", file, url);
        var handles = version.Blocks.OfType<ContentBlock>()
            .Select(b => ForumTopicFields.TryReadPostHeading(b.Text ?? "", out _, out var handle) ? handle : null)
            .OfType<string>().Append(((ForumTopicFields)version.SiteFields).AuthorHandle!).Distinct().ToList();
        Assert.True(handles.Count >= 2);

        AssertUnderTheCap(chunks);
        Assert.All(chunks, chunk => Assert.All(handles, handle =>
        {
            Assert.DoesNotContain(handle, chunk.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(handle, chunk.EmbedText, StringComparison.Ordinal);
            Assert.DoesNotContain(chunk.HeadingPath, p => p.Contains(handle, StringComparison.Ordinal));
        }));
        foreach (var kind in Enum.GetValues<ChunkerKind>())
        {
            Assert.Equal(handles.Order(), chunks.Where(c => c.Chunker == kind).SelectMany(c => c.AuthorHandles).Distinct().Order());
        }
        Assert.Contains(chunks, c => c.Text.Contains("### #1 · 2026-", StringComparison.Ordinal) || c.HeadingPath.Any(p => p.StartsWith("#1 · 2026-", StringComparison.Ordinal)));
    }

    [Fact]
    public void An_artifact_hub_readme_keeps_its_code_fenced_and_stays_under_the_cap()
    {
        var (_, chunks) = Chunk(new ArtifactHubExtractor(Cleaner), "artifacthub", "task-buildah.html", Buildah);

        AssertUnderTheCap(chunks);
        Assert.Contains(chunks, c => c.Chunker == ChunkerKind.Structure && c.Text.Contains("```", StringComparison.Ordinal));
        Assert.All(chunks, c => Assert.Equal(0, CountOf(c.Text, "```") % 2)); // every fence is closed in its own chunk
        Assert.All(chunks, c => Assert.Empty(c.AuthorHandles));
    }

    [Theory]
    [InlineData("jenkins-io", "book-syntax.html", Syntax)]
    [InlineData("jenkins-community", "topic-replies.html", Replies)]
    [InlineData("artifacthub", "task-buildah.html", Buildah)]
    public void No_chunk_of_a_fixture_contains_an_email_address(string site, string file, string url)
    {
        IContentExtractor extractor = site switch
        {
            "jenkins-io" => new JenkinsIoExtractor(Cleaner),
            "jenkins-community" => new JenkinsCommunityExtractor(Cleaner),
            _ => new ArtifactHubExtractor(Cleaner),
        };
        var (_, chunks) = Chunk(extractor, site, file, url);

        Assert.All(chunks, c => Assert.DoesNotMatch(Email(), c.EmbedText));
    }

    private static (DocumentVersion Version, IReadOnlyList<Chunk> Chunks) Chunk(IContentExtractor extractor, string site, string file, string url)
    {
        var candidate = Assert.IsType<ExtractionResult.Extracted>(extractor.Extract(FixtureFiles.Read(site, file), NormalizedUrl.Create(url))).Candidate;
        var valid = Assert.IsType<ValidationResult.Valid>(new DocumentValidator().Validate(candidate with { CapturedAt = DateTimeOffset.UnixEpoch })).Document;
        var version = DocumentVersion.Create(Guid.CreateVersion7(), 1, valid.Content, valid.CapturedAt);
        var chunks = DocumentChunks.Create(version, valid.SiteId, valid.Url);
        Assert.Contains(chunks, c => c.Chunker == ChunkerKind.Structure);
        Assert.Contains(chunks, c => c.Chunker == ChunkerKind.SentenceWindow);
        return (version, chunks);
    }

    private static void AssertUnderTheCap(IEnumerable<Chunk> chunks) =>
        Assert.All(chunks, c => Assert.True(c.TokenCount <= ChunkText.CapTokens, $"{c.Chunker} chunk {c.Ordinal} has {c.TokenCount} tokens."));

    private static string Row(IReadOnlyList<string> cells) => "| " + string.Join(" | ", cells) + " |";

    private static int CountOf(string text, string value) => (text.Length - text.Replace(value, "", StringComparison.Ordinal).Length) / value.Length;

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}")]
    private static partial Regex Email();
}
