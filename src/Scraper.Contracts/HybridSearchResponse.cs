namespace Scraper.Contracts;

/// <summary>
/// The answer of <c>GET /search/hybrid</c>. <see cref="Degraded"/> is true when no worker embedded the question in time
/// (or the model failed): the hits then come from the keyword ranking alone.
/// </summary>
public sealed record HybridSearchResponse(bool Degraded, IReadOnlyList<HybridSearchHit> Hits);
