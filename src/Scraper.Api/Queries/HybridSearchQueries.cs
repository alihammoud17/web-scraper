using Scraper.Application.Ai;
using Scraper.Application.Search;
using Scraper.Contracts;
using Scraper.Domain.Content;

namespace Scraper.Api.Queries;

/// <summary>
/// Hybrid search (P17). A worker embeds the question (<see cref="IQueryEmbedder"/>, request-reply: the API never calls a
/// model, ADR 0020); <see cref="IChunkRetriever"/> returns the keyword and vector candidates and
/// <see cref="RankFusion"/> orders them. Without a vector (no reply in time) the search is keyword only and marked as
/// degraded.
/// </summary>
public sealed class HybridSearchQueries(IQueryEmbedder embedder, IChunkRetriever retriever)
{
    public async Task<HybridSearchResponse> SearchAsync(string text, string? siteId, int top, ChunkerKind chunker, CancellationToken cancellationToken)
    {
        var embedding = await embedder.EmbedAsync(text, cancellationToken);
        var candidates = await retriever.RetrieveAsync(text, embedding, siteId, chunker, cancellationToken);
        var byId = candidates.ToDictionary(c => c.ChunkId);
        var fused = RankFusion.Merge([.. candidates.Select(c => c.Ranked)], top);
        return new HybridSearchResponse(embedding is null, [.. fused.Select(f =>
        {
            var c = byId[f.Chunk.ChunkId];
            return new HybridSearchHit(
                c.ChunkId, c.DocumentId, c.SiteId, c.Url, c.Title, c.HeadingPath, Snippets.ToHtml(c.Snippet),
                c.KeywordRank, c.VectorDistance, f.Score);
        })]);
    }
}
