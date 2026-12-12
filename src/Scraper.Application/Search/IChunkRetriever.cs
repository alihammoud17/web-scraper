using Scraper.Application.Ai;
using Scraper.Domain.Content;

namespace Scraper.Application.Search;

/// <summary>
/// Hybrid retrieval over the chunks of current versions (P17): the keyword top and the vector top, at most
/// <see cref="PerList"/> each, as one list of candidates for <see cref="RankFusion"/>, over one chunker's chunks (P19 compares the two; <c>/ask</c>
/// uses <see cref="ChunkerKind.Structure"/>). Without an embedding the vector ranking is empty (degraded). A port because <c>/ask</c>'s use case (Application, run on a worker) and
/// <c>/search/hybrid</c> (API) both need it, and the SQL lives in Infrastructure.
/// </summary>
public interface IChunkRetriever
{
    /// <summary>How many chunks each ranking contributes before fusion.</summary>
    const int PerList = 20;

    Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(
        string text, QueryEmbedding? embedding, string? siteId, ChunkerKind chunker, CancellationToken cancellationToken);
}
