using Scraper.Application.Search;

namespace Scraper.Application.Tests;

/// <summary>Reciprocal rank fusion (P17): k = 60, positions are 1-based, ties go to the closer chunk, then the smaller id.</summary>
public class RankFusionTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    [Fact]
    public void A_chunk_in_both_lists_sums_its_two_contributions()
    {
        var fused = RankFusion.Merge([new RankedChunk(A, KeywordPosition: 1, VectorPosition: 2, VectorDistance: 0.1)], top: 10);

        Assert.Equal(1.0 / 61 + 1.0 / 62, Assert.Single(fused).Score, precision: 12);
    }

    [Fact]
    public void Both_lists_beat_one_list_at_the_same_position()
    {
        var fused = RankFusion.Merge(
        [
            new RankedChunk(A, KeywordPosition: 1, VectorPosition: null, VectorDistance: null),
            new RankedChunk(B, KeywordPosition: 2, VectorPosition: 1, VectorDistance: 0.3),
        ], top: 10);

        Assert.Equal([B, A], fused.Select(f => f.Chunk.ChunkId));
        Assert.Equal(1.0 / 61, fused[1].Score, precision: 12);
    }

    [Fact]
    public void A_tie_goes_to_the_closer_chunk_then_to_the_smaller_id()
    {
        var fused = RankFusion.Merge(
        [
            new RankedChunk(C, KeywordPosition: 3, VectorPosition: null, VectorDistance: 0.4), // 1/63
            new RankedChunk(B, KeywordPosition: null, VectorPosition: 3, VectorDistance: 0.2), // 1/63, closer
            new RankedChunk(A, KeywordPosition: 3, VectorPosition: null, VectorDistance: null), // 1/63, no distance
        ], top: 10);

        Assert.Equal([B, C, A], fused.Select(f => f.Chunk.ChunkId));
        Assert.Equal([B, C, A], RankFusion.Merge([.. fused.Select(f => f.Chunk).Reverse()], top: 10).Select(f => f.Chunk.ChunkId));
    }

    [Fact]
    public void Same_score_and_no_distance_falls_back_to_the_id()
    {
        var fused = RankFusion.Merge(
        [
            new RankedChunk(B, KeywordPosition: 1, VectorPosition: null, VectorDistance: null),
            new RankedChunk(A, KeywordPosition: 1, VectorPosition: null, VectorDistance: null),
        ], top: 10);

        Assert.Equal([A, B], fused.Select(f => f.Chunk.ChunkId));
    }

    [Fact]
    public void Top_cuts_the_list_and_no_candidates_give_no_hits()
    {
        var candidates = new[] { A, B, C }.Select((id, i) => new RankedChunk(id, i + 1, null, null)).ToList();

        Assert.Equal([A, B], RankFusion.Merge(candidates, top: 2).Select(f => f.Chunk.ChunkId));
        Assert.Empty(RankFusion.Merge([], top: 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => RankFusion.Merge(candidates, top: 0));
    }

    [Fact]
    public void Without_a_vector_the_keyword_order_is_kept()
    {
        var keywordOnly = new[] { C, A, B }.Select((id, i) => new RankedChunk(id, i + 1, null, null)).ToList();

        Assert.Equal([C, A, B], RankFusion.Merge(keywordOnly, top: 10).Select(f => f.Chunk.ChunkId));
    }
}
