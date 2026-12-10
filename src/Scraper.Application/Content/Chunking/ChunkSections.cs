using Scraper.Domain.Content;

namespace Scraper.Application.Content.Chunking;

/// <summary>
/// A version's blocks grouped by heading: each section is a heading (if any) and the blocks up to the next heading, with
/// the path of headings above it. A forum post heading "#N · handle · date" becomes "#N · date" in the path and the text,
/// and its handle becomes the section's author (also for the post's own sub-headings), so handles stay out of chunk text;
/// "@handle" mentions of the topic's post authors are masked too.
/// </summary>
internal static class ChunkSections
{
    public sealed record Section(
        IReadOnlyList<string> Path, string? HeadingLine, IReadOnlyList<string> Authors, IReadOnlyList<Block> Body, IReadOnlyCollection<string> TopicHandles)
    {
        /// <summary>A block of this section as parts, with personal data masked.</summary>
        public BlockParts Parts(Block block) => BlockParts.From(block, TopicHandles);

        /// <summary>The heading line and every block, as Markdown separated by blank lines.</summary>
        public string Render() =>
            string.Join("\n\n", Body.Select(b => Parts(b).Render()).Prepend(HeadingLine).Where(t => !string.IsNullOrEmpty(t)));
    }

    public static IReadOnlyList<Section> Split(DocumentVersion version)
    {
        var forum = version.SiteFields is ForumTopicFields;
        var blocks = version.Blocks.OrderBy(b => b.Ordinal).ToList();
        IReadOnlyCollection<string> topicHandles = forum ? TopicHandles(blocks, (ForumTopicFields)version.SiteFields) : [];
        var sections = new List<Section>();
        var stack = new List<(int Level, string Text)>();
        string? author = null;
        string? headingLine = null;
        var body = new List<Block>();

        foreach (var block in blocks)
        {
            if (block is not ContentBlock { Kind: ContentBlockKind.Heading } heading)
            {
                body.Add(block);
                continue;
            }
            Close();
            var level = heading.HeadingLevel ?? 1;
            var text = heading.Text ?? "";
            if (forum && ForumTopicFields.TryReadPostHeading(text, out var withoutHandle, out var handle))
            {
                text = withoutHandle;
                author = handle;
            }
            text = ChunkText.MaskPersonalData(text, topicHandles);
            stack.RemoveAll(h => h.Level >= level);
            stack.Add((level, text));
            headingLine = new string('#', level) + " " + text;
        }
        Close();
        return sections;

        void Close()
        {
            if (headingLine is not null || body.Count > 0)
            {
                sections.Add(new Section([.. stack.Select(h => h.Text)], headingLine, author is null ? [] : [author], [.. body], topicHandles));
            }
            headingLine = null;
            body.Clear();
        }
    }

    /// <summary>The handles of every post's author, and the topic's.</summary>
    private static HashSet<string> TopicHandles(IEnumerable<Block> blocks, ForumTopicFields fields)
    {
        var handles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var heading in blocks.OfType<ContentBlock>().Where(b => b.Kind == ContentBlockKind.Heading))
        {
            if (ForumTopicFields.TryReadPostHeading(heading.Text ?? "", out _, out var handle) && handle is not null)
            {
                handles.Add(handle);
            }
        }
        if (fields.AuthorHandle is { } author)
        {
            handles.Add(author);
        }
        return handles;
    }
}
