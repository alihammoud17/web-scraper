namespace Scraper.Domain.Content;

/// <summary>
/// The extracted content of one page (1:1 with a content page). Listing pages, such as the forum's
/// <c>/latest?page=N</c>, have no document. The content itself lives in immutable versions.
/// </summary>
public sealed class Document
{
    private Document()
    {
    }

    public Guid Id { get; private set; }

    public Guid PageId { get; private set; }

    public DocumentKind Kind { get; private set; }

    /// <summary>The latest version seen; null until the first version is stored.</summary>
    public Guid? CurrentVersionId { get; private set; }

    public DateTimeOffset FirstSeenAt { get; private set; }

    /// <summary>
    /// Fetch time of the newest processed response. An older fetch that commits later (it lost a race) must not move
    /// <see cref="CurrentVersionId"/> back: newest fetch wins, as for pages.
    /// </summary>
    public DateTimeOffset? LastProcessedAt { get; private set; }

    /// <summary>True when a response fetched at <paramref name="fetchedAt"/> is at least as new as the last one processed.</summary>
    public bool IsNewerOrSame(DateTimeOffset fetchedAt) => LastProcessedAt is null || fetchedAt >= LastProcessedAt;

    public static Document Create(Guid pageId, DocumentKind kind, DateTimeOffset firstSeenAt) =>
        new() { Id = Guid.CreateVersion7(), PageId = pageId, Kind = kind, FirstSeenAt = firstSeenAt };

    /// <summary>
    /// Points the document at a version (a new one, or an earlier one after a content revert) for a response fetched at
    /// <paramref name="fetchedAt"/>. Ignored when an equally new or newer response was already processed.
    /// </summary>
    public void SetCurrentVersion(DocumentVersion version, DateTimeOffset fetchedAt)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (version.DocumentId != Id)
        {
            throw new ArgumentException("The version belongs to another document.", nameof(version));
        }
        if (!IsNewerOrSame(fetchedAt))
        {
            return;
        }
        CurrentVersionId = version.Id;
        LastProcessedAt = fetchedAt;
    }
}
