namespace Scraper.Domain.Content;

/// <summary>
/// An immutable snapshot of a document's content. (document, content hash) is unique: a re-crawl
/// with unchanged content creates no new version (ADR 0009).
/// </summary>
public sealed class DocumentVersion
{
    private readonly List<Block> _blocks = [];

    private DocumentVersion()
    {
    }

    public Guid Id { get; private set; }

    public Guid DocumentId { get; private set; }

    /// <summary>1, 2, 3, … per document, in the order the versions were first seen (assigned by the store).</summary>
    public int VersionNumber { get; private set; }

    public ContentHash ContentHash { get; private set; } = null!;

    public DateTimeOffset CapturedAt { get; private set; }

    public string Title { get; private set; } = null!;

    /// <summary>The cross-site join key for Phase 2; indexed.</summary>
    public string? VehicleName { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public SiteFields SiteFields { get; private set; } = null!;

    /// <summary>
    /// Shared concepts (plugin ids, tools such as maven, docker, kubernetes) that link documents across sites for Phase 2.
    /// Derived from the content by rules, so they are <b>not</b> part of the hash: a changed dictionary must not create
    /// fake versions (ADR 0009).
    /// </summary>
    public IReadOnlyList<string> Concepts { get; private set; } = [];

    /// <summary>Blocks in document order (<see cref="Block.Ordinal"/> 0, 1, 2, …).</summary>
    public IReadOnlyList<Block> Blocks => _blocks;

    public static DocumentVersion Create(
        Guid documentId, int versionNumber, DocumentContent content, DateTimeOffset capturedAt, IReadOnlyList<string>? concepts = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(versionNumber, 1);
        ArgumentNullException.ThrowIfNull(content);
        var version = new DocumentVersion
        {
            Id = Guid.CreateVersion7(),
            DocumentId = documentId,
            VersionNumber = versionNumber,
            ContentHash = content.ComputeHash(),
            CapturedAt = capturedAt,
            Title = content.Title,
            VehicleName = content.VehicleName,
            PublishedAt = content.PublishedAt,
            SiteFields = content.SiteFields,
            Concepts = concepts ?? [],
        };
        for (var i = 0; i < content.Blocks.Count; i++)
        {
            content.Blocks[i].Ordinal = i;
            version._blocks.Add(content.Blocks[i]);
        }
        return version;
    }
}
