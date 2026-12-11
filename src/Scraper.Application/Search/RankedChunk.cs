namespace Scraper.Application.Search;

/// <summary>
/// A candidate of hybrid search (P17): a chunk and its 1-based position in each ranking it made (null when it isn't in
/// that list's top), plus its cosine distance to the question (null without a question vector) for breaking ties.
/// </summary>
public sealed record RankedChunk(Guid ChunkId, int? KeywordPosition, int? VectorPosition, double? VectorDistance);
