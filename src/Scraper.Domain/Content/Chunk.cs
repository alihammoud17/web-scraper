using Scraper.Domain.Urls;

namespace Scraper.Domain.Content;

/// <summary>
/// A piece of one document version, cut from its blocks, that Phase 2 embeds (P16b), retrieves (P17) and cites (P18a).
/// Written once, with its new version; (version, chunker, ordinal) is unique. Forum author handles are kept in
/// <see cref="AuthorHandles"/> for attribution and never appear in <see cref="Text"/> or <see cref="EmbedText"/>.
/// </summary>
public sealed class Chunk
{
    private Chunk()
    {
    }

    public Guid Id { get; private set; }

    public Guid DocumentId { get; private set; }

    public Guid DocumentVersionId { get; private set; }

    public string SiteId { get; private set; } = null!;

    public NormalizedUrl SourceUrl { get; private set; } = null!;

    public ChunkerKind Chunker { get; private set; }

    /// <summary>0, 1, 2, … per version and chunker, in document order.</summary>
    public int Ordinal { get; private set; }

    /// <summary>The headings above the chunk, outermost first (forum posts as "#N · date", without the handle).</summary>
    public IReadOnlyList<string> HeadingPath { get; private set; } = [];

    /// <summary>The chunk's own text (light Markdown): the excerpt shown and cited.</summary>
    public string Text { get; private set; } = null!;

    /// <summary>Exactly what is embedded: "page title › heading path", a blank line, then <see cref="Text"/>.</summary>
    public string EmbedText { get; private set; } = null!;

    /// <summary>Estimated tokens of <see cref="EmbedText"/> (characters / 4, rounded up; there is no tokenizer here).</summary>
    public int TokenCount { get; private set; }

    /// <summary>SHA-256 of <see cref="EmbedText"/>: with the model, the embedding cache key (ADR 0020).</summary>
    public ContentHash ContentHash { get; private set; } = null!;

    /// <summary>The forum handles of the posts in this chunk; empty for the other sites.</summary>
    public IReadOnlyList<string> AuthorHandles { get; private set; } = [];

    public static Chunk Create(
        DocumentVersion version, string siteId, NormalizedUrl sourceUrl, ChunkerKind chunker, int ordinal,
        IReadOnlyList<string> headingPath, string text, string embedText, int tokenCount, IReadOnlyList<string> authorHandles)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentNullException.ThrowIfNull(sourceUrl);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        ArgumentNullException.ThrowIfNull(embedText);
        return new Chunk
        {
            Id = Guid.CreateVersion7(),
            DocumentId = version.DocumentId,
            DocumentVersionId = version.Id,
            SiteId = siteId,
            SourceUrl = sourceUrl,
            Chunker = chunker,
            Ordinal = ordinal,
            HeadingPath = [.. headingPath],
            Text = text,
            EmbedText = embedText,
            TokenCount = tokenCount,
            ContentHash = ContentHash.Compute(embedText),
            AuthorHandles = [.. authorHandles],
        };
    }
}
