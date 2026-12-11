namespace Scraper.Contracts;

/// <summary>
/// An item of <c>GET /search/hybrid</c>, best first: one chunk of a document's current version. <see cref="Snippet"/> is
/// safe HTML (the chunk's text HTML-encoded, the matched words in <c>&lt;mark&gt;</c>). <see cref="KeywordRank"/> is
/// PostgreSQL's <c>ts_rank</c>, null when the chunk doesn't contain a word of the question; <see cref="VectorDistance"/> is
/// the cosine distance to the question (0 = same direction), null in a degraded search. <see cref="Score"/> is the
/// reciprocal rank fusion of the two rankings, which decides the order.
/// </summary>
public sealed record HybridSearchHit(
    Guid ChunkId,
    Guid DocumentId,
    string SiteId,
    string Url,
    string Title,
    IReadOnlyList<string> HeadingPath,
    string Snippet,
    double? KeywordRank,
    double? VectorDistance,
    double Score);
