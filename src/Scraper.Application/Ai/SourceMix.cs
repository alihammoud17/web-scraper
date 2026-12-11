using Scraper.Application.Search;

namespace Scraper.Application.Ai;

/// <summary>
/// The multi-source rule of <c>/ask</c> (P18a): the excerpts are the fused top <c>count</c>, but when no site was asked
/// for and all of them come from one site, the last one gives way to the best-fused chunk from another site, if that
/// chunk is itself within the distance gate. The best <c>count - 1</c> always stay, a second source comes in only when it
/// is relevant (a forum report next to the documentation, say), and the result is the same on every run.
/// </summary>
public static class SourceMix
{
    public static IReadOnlyList<RetrievedChunk> Pick(IReadOnlyList<RetrievedChunk> fused, int count, string? siteId, double maxDistance)
    {
        ArgumentNullException.ThrowIfNull(fused);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 2);
        var top = fused.Take(count).ToList();
        if (siteId is not null || top.Count < count || top.Any(c => c.SiteId != top[0].SiteId))
        {
            return top;
        }
        var other = fused.Skip(count).FirstOrDefault(c => c.SiteId != top[0].SiteId && c.VectorDistance <= maxDistance);
        if (other is not null)
        {
            top[^1] = other;
        }
        return top;
    }
}
