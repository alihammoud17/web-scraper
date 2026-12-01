using System.Text.Json;

namespace Scraper.Contracts;

/// <summary>
/// An item of <c>GET /documents</c>. Status is "active" or "removed" (the page answered 404/410; nothing is deleted).
/// <see cref="ChangedAt"/> is when the current version was captured, i.e. when the content last changed.
/// </summary>
public sealed record DocumentSummary(
    Guid Id,
    string SiteId,
    string Url,
    string Kind,
    string Title,
    string Status,
    int CurrentVersion,
    DateTimeOffset ChangedAt,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset? RemovedAt);

/// <summary>
/// One structured block, in order. Type is "heading", "paragraph", "list", "code" or "table"; only the fields of that
/// type are set (text and level for a heading, items and ordered for a list, text and language for code, caption,
/// header and rows for a table).
/// </summary>
public sealed record BlockDto(
    int Ordinal,
    string Type,
    string? Text,
    int? HeadingLevel,
    IReadOnlyList<string>? Items,
    bool? Ordered,
    string? Language,
    string? Caption,
    IReadOnlyList<string>? Header,
    IReadOnlyList<IReadOnlyList<string>>? Rows);

/// <summary>The latest counters seen on the page (kept out of the content hash, ADR 0009); null when the site has none.</summary>
public sealed record MetricsDto(DateTimeOffset CapturedAt, long? Likes, long? Views, long? Replies, long? Stars);

/// <summary>
/// Body of <c>GET /documents/{id}</c>: the document's current version with its blocks, concepts and site-specific fields
/// (<see cref="SiteFields"/> is the stored JSON as is; its <c>site</c> property says which shape it has).
/// </summary>
public sealed record DocumentResponse(
    Guid Id,
    Guid PageId,
    string SiteId,
    string Url,
    string Kind,
    string Status,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset? RemovedAt,
    Guid VersionId,
    int VersionNumber,
    string Title,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CapturedAt,
    string ContentHash,
    IReadOnlyList<string> Concepts,
    JsonElement SiteFields,
    IReadOnlyList<BlockDto> Blocks,
    MetricsDto? LatestMetrics);

/// <summary>An item of <c>GET /documents/{id}/versions</c>, newest first: one per distinct content hash.</summary>
public sealed record DocumentVersionSummary(Guid Id, int VersionNumber, string ContentHash, DateTimeOffset CapturedAt, string Title, int BlockCount, bool IsCurrent);
