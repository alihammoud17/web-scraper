using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Content;

/// <summary>What an extractor made of a page.</summary>
public abstract record ExtractionResult
{
    private ExtractionResult()
    {
    }

    /// <summary>A listing, search or tool page: crawled for its links, but it has no document.</summary>
    public sealed record NotADocument : ExtractionResult;

    public sealed record Extracted(DocumentCandidate Candidate) : ExtractionResult;

    /// <summary>The page looked like a document but couldn't be read (e.g. an unparseable value).</summary>
    public sealed record Failed(string Reason) : ExtractionResult;
}

/// <summary>
/// An extracted, not yet validated document. Fields may be missing; <see cref="IDocumentValidator"/> decides whether it
/// becomes a stored version or a rejection. <see cref="CapturedAt"/> is set by the pipeline (the fetch time).
/// <see cref="PluginIds"/> are plugin ids the extractor found (links to plugins.jenkins.io); they seed the concepts.
/// </summary>
public sealed record DocumentCandidate(
    string SiteId,
    NormalizedUrl Url,
    DocumentKind Kind,
    string? Title,
    string? VehicleName,
    DateTimeOffset? PublishedAt,
    SiteFields? SiteFields,
    IReadOnlyList<Block> Blocks,
    ContentMetrics? Metrics = null,
    DateTimeOffset? CapturedAt = null,
    IReadOnlyList<string>? PluginIds = null);

/// <summary>Volatile counters seen on the page. Stored as a metrics snapshot, never hashed (ADR 0009).</summary>
public sealed record ContentMetrics(long? Downloads, long? Likes, long? Views, long? Replies = null, long? Stars = null);
