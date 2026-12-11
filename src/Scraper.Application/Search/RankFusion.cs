namespace Scraper.Application.Search;

/// <summary>
/// Reciprocal rank fusion (RRF) for hybrid search (P17): merges the keyword and the vector ranking by position, not by
/// score, because the two scores don't compare (<c>ts_rank</c>: higher is better, no fixed scale; cosine distance: lower
/// is better, 0..2). A chunk gets <c>1 / (k + position)</c> from each list it is in, and the sums decide: one both lists
/// found beats one only a single list found, unless the single one ranked much higher. Ties are real (3rd in one list
/// only and 3rd in the other only both score <c>1 / (k + 3)</c>), so they go to the closer chunk, then the smaller id:
/// the same order on every run. Without a question vector (degraded search) the keyword order is kept as it is.
/// </summary>
public static class RankFusion
{
    /// <summary>The usual constant from the RRF paper (Cormack et al., 2009): it damps the weight of the very top positions.</summary>
    public const int K = 60;

    public static IReadOnlyList<(RankedChunk Chunk, double Score)> Merge(IReadOnlyList<RankedChunk> candidates, int top)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentOutOfRangeException.ThrowIfLessThan(top, 1);
        return [.. candidates
            .Select(chunk => (Chunk: chunk, Score: Contribution(chunk.KeywordPosition) + Contribution(chunk.VectorPosition)))
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Chunk.VectorDistance ?? double.MaxValue)
            .ThenBy(c => c.Chunk.ChunkId)
            .Take(top)];
    }

    private static double Contribution(int? position) => position is { } p ? 1.0 / (K + p) : 0;
}
