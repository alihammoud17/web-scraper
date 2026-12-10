using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Content.Chunking;

/// <summary>Both chunkers' chunks for one version (P16a): written with every new version.</summary>
public static class DocumentChunks
{
    public static IReadOnlyList<Chunk> Create(DocumentVersion version, string siteId, NormalizedUrl sourceUrl) =>
        [.. StructureChunker.Split(version, siteId, sourceUrl), .. SentenceWindowChunker.Split(version, siteId, sourceUrl)];
}
