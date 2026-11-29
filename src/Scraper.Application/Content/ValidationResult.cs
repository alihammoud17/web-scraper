using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Content;

public abstract record ValidationResult
{
    private ValidationResult()
    {
    }

    public sealed record Valid(ValidDocument Document) : ValidationResult;

    /// <summary>Every problem found, e.g. "missing title", "missing manufacturer".</summary>
    public sealed record Invalid(IReadOnlyList<string> Reasons) : ValidationResult;
}

/// <summary>
/// A candidate that passed validation, with its canonical content and hash (ADR 0009). The document ID, version ID and
/// version number are assigned when it is written; the schema guarantees them (primary keys, NOT NULL, unique).
/// <see cref="Concepts"/> come from <see cref="ConceptTagger"/> and are not part of the hash.
/// </summary>
public sealed record ValidDocument(
    string SiteId,
    NormalizedUrl Url,
    DocumentKind Kind,
    DocumentContent Content,
    ContentHash Hash,
    DateTimeOffset CapturedAt,
    ContentMetrics? Metrics,
    IReadOnlyList<string> Concepts);
