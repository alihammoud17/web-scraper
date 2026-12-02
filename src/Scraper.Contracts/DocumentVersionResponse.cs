namespace Scraper.Contracts;

/// <summary>Body of <c>GET /documents/{id}/versions/{number}</c>: one version with its ordered blocks (for comparing versions).</summary>
public sealed record DocumentVersionResponse(
    Guid Id,
    Guid DocumentId,
    int VersionNumber,
    string ContentHash,
    DateTimeOffset CapturedAt,
    string Title,
    bool IsCurrent,
    IReadOnlyList<BlockDto> Blocks);
