using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Content.Chunking;

/// <summary>
/// The default chunker: chunks follow the document's headings. Sections are taken in order; a chunk below
/// <see cref="ChunkText.MinTokens"/> takes in the next section while the result stays within <see cref="ChunkText.MaxTokens"/>
/// (its heading path is then the sections' common path, and their headings stay in its text). A section too large for one
/// chunk is split between blocks, and a block too large for one chunk between its rows, items, lines or sentences.
/// </summary>
public static class StructureChunker
{
    public static IReadOnlyList<Chunk> Split(DocumentVersion version, string siteId, NormalizedUrl sourceUrl)
    {
        ArgumentNullException.ThrowIfNull(version);
        var chunks = new List<Chunk>();
        var open = new List<ChunkSections.Section>();

        foreach (var section in ChunkSections.Split(version))
        {
            var text = section.Render();
            if (text.Length == 0)
            {
                continue;
            }
            if (ChunkText.EstimateTokens(ChunkText.EmbedText(version.Title, section.Path, text)) > ChunkText.MaxTokens)
            {
                Flush();
                foreach (var piece in Pieces(version.Title, section))
                {
                    Add(section.Path, piece, section.Authors);
                }
                continue;
            }
            if (open.Count > 0)
            {
                var (path, body) = Merge(open);
                var (mergedPath, mergedBody) = Merge([.. open, section]);
                if (ChunkText.EstimateTokens(ChunkText.EmbedText(version.Title, path, body)) < ChunkText.MinTokens
                    && ChunkText.EstimateTokens(ChunkText.EmbedText(version.Title, mergedPath, mergedBody)) <= ChunkText.MaxTokens)
                {
                    open.Add(section);
                    continue;
                }
                Flush();
            }
            open.Add(section);
        }
        Flush();
        return chunks;

        void Flush()
        {
            if (open.Count == 0)
            {
                return;
            }
            var (path, body) = Merge(open);
            Add(path, body, [.. open.SelectMany(s => s.Authors)]);
            open.Clear();
        }

        void Add(IReadOnlyList<string> path, string body, IReadOnlyList<string> authors)
        {
            var embedText = ChunkText.EmbedText(version.Title, path, body);
            chunks.Add(Chunk.Create(
                version, siteId, sourceUrl, ChunkerKind.Structure, chunks.Count, path, body, embedText,
                ChunkText.EstimateTokens(embedText), [.. authors.Distinct(StringComparer.Ordinal)]));
        }
    }

    private static (IReadOnlyList<string> Path, string Body) Merge(IReadOnlyList<ChunkSections.Section> sections)
    {
        var path = sections[0].Path;
        foreach (var section in sections.Skip(1))
        {
            path = [.. path.Zip(section.Path).TakeWhile(p => p.First == p.Second).Select(p => p.First)];
        }
        return (path, string.Join("\n\n", sections.Select(s => s.Render())));
    }

    /// <summary>A section too large for one chunk: its heading line and blocks (split if needed), packed between blocks.</summary>
    private static IEnumerable<string> Pieces(string title, ChunkSections.Section section)
    {
        var budget = ChunkText.BodyBudget(title, section.Path);
        var items = section.Body.SelectMany(block => section.Parts(block).Pack(budget));
        if (section.HeadingLine is { } heading)
        {
            items = items.Prepend(heading.Length <= budget ? heading : heading[..(budget - 1)] + "…");
        }
        return ChunkText.Pack(items, "\n\n", budget).Select(group => string.Join("\n\n", group));
    }
}
