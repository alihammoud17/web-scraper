using Scraper.Application.Ai;
using static Scraper.Application.Tests.AskTestData;

namespace Scraper.Application.Tests;

/// <summary>The multi-source rule (P18a): a single-site top k gives its last place to a relevant chunk of another site.</summary>
public class SourceMixTests
{
    private const double Gate = 0.33;

    [Fact]
    public void A_single_site_top_gives_its_last_place_to_the_best_relevant_chunk_of_another_site()
    {
        var fused = Fused("a", "b", "c", "d", "e", "f", "g").Append(Chunk("forum1", site: "jenkins-community", distance: 0.4))
            .Append(Chunk("forum2", site: "jenkins-community", distance: 0.3)).Append(Chunk("forum3", site: "jenkins-community", distance: 0.1)).ToList();

        var picked = SourceMix.Pick(fused, 6, siteId: null, Gate);

        Assert.Equal(["a", "b", "c", "d", "e", "forum2"], picked.Select(Key)); // forum1 is too far
    }

    [Fact]
    public void No_swap_when_the_other_site_is_too_far()
    {
        var fused = Fused("a", "b", "c", "d", "e", "f").Append(Chunk("forum", site: "jenkins-community", distance: 0.5)).ToList();

        Assert.Equal(["a", "b", "c", "d", "e", "f"], SourceMix.Pick(fused, 6, null, Gate).Select(Key));
    }

    [Fact]
    public void No_swap_when_a_site_was_asked_for()
    {
        var fused = Fused("a", "b", "c", "d", "e", "f").Append(Chunk("forum", site: "jenkins-community", distance: 0.1)).ToList();

        Assert.Equal(["a", "b", "c", "d", "e", "f"], SourceMix.Pick(fused, 6, "jenkins-io", Gate).Select(Key));
    }

    [Fact]
    public void An_already_mixed_top_is_kept_as_it_is()
    {
        var fused = Fused("a", "b").Append(Chunk("forum", site: "jenkins-community")).Concat(Fused("c", "d", "e", "f")).ToList();

        Assert.Equal(["a", "b", "forum", "c", "d", "e"], SourceMix.Pick(fused, 6, null, Gate).Select(Key));
    }

    [Fact]
    public void Fewer_candidates_than_places_are_all_kept()
    {
        Assert.Equal(["a", "b"], SourceMix.Pick(Fused("a", "b").ToList(), 6, null, Gate).Select(Key));
    }

    private static IEnumerable<Scraper.Application.Search.RetrievedChunk> Fused(params string[] keys) => keys.Select(k => Chunk(k));

    private static string Key(Scraper.Application.Search.RetrievedChunk c) => c.HeadingPath[^1];
}
