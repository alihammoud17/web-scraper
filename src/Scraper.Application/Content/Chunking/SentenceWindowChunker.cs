using System.Text;
using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Content.Chunking;

/// <summary>
/// The comparison chunker for P19: overlapping windows of up to <see cref="WindowSize"/> "sentences" (a paragraph's
/// sentences, a list item, a table row, or a code block, split between lines if too long), the next window starting
/// <see cref="Overlap"/> sentences before the previous one ended, each window cut short at <see cref="ChunkText.MaxTokens"/>.
/// A window's heading path is its first sentence's; headings are not sentences. A window that starts inside a table, or
/// enters one, repeats its caption and header row first.
/// </summary>
public static class SentenceWindowChunker
{
    public const int WindowSize = 5;
    public const int Overlap = 2;

    public static IReadOnlyList<Chunk> Split(DocumentVersion version, string siteId, NormalizedUrl sourceUrl)
    {
        ArgumentNullException.ThrowIfNull(version);
        var units = Units(version);
        var chunks = new List<Chunk>();
        var start = 0;
        while (start < units.Count)
        {
            var path = units[start].Path;
            var count = 1;
            var body = Render(units, start, 1);
            while (count < WindowSize && start + count < units.Count)
            {
                var longer = Render(units, start, count + 1);
                if (ChunkText.EstimateTokens(ChunkText.EmbedText(version.Title, path, longer)) > ChunkText.MaxTokens)
                {
                    break;
                }
                body = longer;
                count++;
            }
            var embedText = ChunkText.EmbedText(version.Title, path, body);
            var authors = units.Skip(start).Take(count).SelectMany(u => u.Authors).Distinct(StringComparer.Ordinal).ToList();
            chunks.Add(Chunk.Create(
                version, siteId, sourceUrl, ChunkerKind.SentenceWindow, chunks.Count, path, body, embedText,
                ChunkText.EstimateTokens(embedText), authors));
            if (start + count >= units.Count)
            {
                break;
            }
            start += Math.Max(1, count - Overlap);
        }
        return chunks;
    }

    private static List<Unit> Units(DocumentVersion version)
    {
        var units = new List<Unit>();
        foreach (var section in ChunkSections.Split(version))
        {
            var budget = ChunkText.BodyBudget(version.Title, section.Path);
            foreach (var block in section.Body)
            {
                var parts = section.Parts(block);
                if (parts.IsTable)
                {
                    var header = parts.HeaderWithin(budget);
                    var tableHeader = header.Length > 0 ? header.TrimEnd('\n') : null;
                    units.AddRange(parts.FittedParts(budget - header.Length)
                        .Select(row => new Unit(section.Path, section.Authors, row, block.Id, "\n", tableHeader)));
                }
                else if (block is ContentBlock { Kind: ContentBlockKind.Code })
                {
                    units.AddRange(parts.Pack(budget).Select(piece => new Unit(section.Path, section.Authors, piece, block.Id, "\n", null)));
                }
                else
                {
                    units.AddRange(parts.FittedParts(budget)
                        .Select(part => new Unit(section.Path, section.Authors, part, block.Id, parts.Separator, null)));
                }
            }
        }
        return units;
    }

    private static string Render(List<Unit> units, int start, int count)
    {
        var text = new StringBuilder();
        for (var i = start; i < start + count; i++)
        {
            var unit = units[i];
            var sameBlock = i > start && units[i - 1].BlockId == unit.BlockId;
            if (i > start)
            {
                text.Append(sameBlock ? unit.Separator : "\n\n");
            }
            if (unit.TableHeader is { } header && !sameBlock)
            {
                text.Append(header).Append('\n');
            }
            text.Append(unit.Text);
        }
        return text.ToString();
    }

    /// <summary>One sentence: <see cref="Separator"/> joins it to the previous sentence of the same block.</summary>
    private sealed record Unit(IReadOnlyList<string> Path, IReadOnlyList<string> Authors, string Text, Guid BlockId, string Separator, string? TableHeader);
}
