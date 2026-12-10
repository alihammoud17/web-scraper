namespace Scraper.Application.Ai;

/// <summary>
/// The configured embedding model (<c>Ai__Embedding__Model</c>, <c>Ai__Embedding__Dimensions</c>): half of the embedding
/// cache key, and the vector size every embedding must have (the vector column's, ADR 0021).
/// </summary>
public sealed record EmbeddingModel(string Name, int Dimensions);
