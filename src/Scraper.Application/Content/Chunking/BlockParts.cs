using Scraper.Domain.Content;

namespace Scraper.Application.Content.Chunking;

/// <summary>
/// One block as light Markdown, made of the parts it may be split between: a paragraph's sentences, a list's items, a
/// code block's lines or a table's rows. A table's caption and header row form its <see cref="Header"/>, repeated in every
/// piece, so a table is split between rows and never inside one. Personal data is already masked
/// (<see cref="ChunkText.MaskPersonalData"/>).
/// </summary>
internal sealed record BlockParts(string Prefix, string Header, IReadOnlyList<string> Parts, string Separator, string Suffix, bool IsTable)
{
    public static BlockParts From(Block block, IReadOnlyCollection<string> authorHandles)
    {
        string Mask(string text) => ChunkText.MaskPersonalData(text, authorHandles);
        string Row(IReadOnlyList<string> cells) => "| " + string.Join(" | ", cells.Select(Mask)) + " |";
        return block switch
        {
            TableBlock table => new(
                "",
                (table.Caption is { } caption ? Mask(caption) + "\n" : "") + (table.Header.Count > 0 ? Row(table.Header) + "\n" : ""),
                [.. table.Rows.Select(Row)], "\n", "", IsTable: true),
            ContentBlock { Kind: ContentBlockKind.List } list => new(
                "", "", [.. (list.ListItems ?? []).Select((item, i) => (list.ListOrdered == true ? $"{i + 1}. " : "- ") + Mask(item))], "\n", "", false),
            ContentBlock { Kind: ContentBlockKind.Code } code => new(
                $"```{code.CodeLanguage}\n", "", Mask(code.Text ?? "").Split('\n'), "\n", "\n```", false),
            ContentBlock content => new("", "", ChunkText.Sentences(Mask(content.Text ?? "")), " ", "", false),
            _ => throw new ArgumentException($"Unknown block type {block.GetType().Name}.", nameof(block)),
        };
    }

    public string Render() => Render(Parts);

    /// <summary>The whole block if it fits in <paramref name="maxChars"/>, otherwise pieces that each fit, split between parts.</summary>
    public IReadOnlyList<string> Pack(int maxChars)
    {
        var whole = Render();
        if (whole.Length <= maxChars)
        {
            return whole.Length > 0 ? [whole] : [];
        }
        var header = HeaderWithin(maxChars);
        var room = maxChars - Prefix.Length - header.Length - Suffix.Length;
        return [.. ChunkText.Pack(FittedParts(room), Separator, room).Select(group => Prefix + header + string.Join(Separator, group) + Suffix)];
    }

    /// <summary>
    /// The parts, each at most <paramref name="room"/> characters: a longer table row is truncated (a row is never split),
    /// any other part is cut at whitespace.
    /// </summary>
    public IReadOnlyList<string> FittedParts(int room) =>
        [.. Parts.SelectMany(part => part.Length <= room ? [part]
            : IsTable ? [part[..(room - 1)] + "…"]
            : ChunkText.CutAtWhitespace(part, room))];

    /// <summary>The header to repeat, cut to half the budget if it is longer (a very wide table).</summary>
    public string HeaderWithin(int maxChars) => Header.Length <= maxChars / 2 ? Header : Header[..((maxChars / 2) - 2)] + "…\n";

    private string Render(IEnumerable<string> parts) => Parts.Count == 0 ? "" : Prefix + Header + string.Join(Separator, parts) + Suffix;
}
