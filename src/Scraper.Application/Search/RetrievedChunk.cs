namespace Scraper.Application.Search;

/// <summary>
/// A candidate of hybrid retrieval (P17, P18a): a current chunk with its document, its 1-based position in each ranking it
/// made (null when outside that list's top), its keyword rank and vector distance (null when it has no word of the
/// question, or no vector), the chunk text, a <c>ts_headline</c> snippet (raw, see <see cref="Snippets"/>) and its
/// document's licence (null when none is known: such chunks are never sent to the chat model).
/// </summary>
public sealed record RetrievedChunk(
    Guid ChunkId,
    Guid DocumentId,
    string SiteId,
    string Url,
    string Title,
    IReadOnlyList<string> HeadingPath,
    string Text,
    string Snippet,
    string? Licence,
    int? KeywordPosition,
    int? VectorPosition,
    double? KeywordRank,
    double? VectorDistance)
{
    public RankedChunk Ranked => new(ChunkId, KeywordPosition, VectorPosition, VectorDistance);
}
