namespace Scraper.Application.Ai;

/// <summary>
/// The embedding cache (<c>embeddings</c>, ADR 0020): one vector per (model, chunk content hash), shared by every chunk
/// with that text, across versions and documents.
/// </summary>
public interface IEmbeddingStore
{
    /// <summary>The version's chunks (both chunkers) with no embedding for the model yet, one per hash, and how many are cached.</summary>
    Task<PendingChunks> GetPendingAsync(Guid documentVersionId, string model, CancellationToken cancellationToken);

    /// <summary>Stores the vectors in one short transaction; a hash already stored for the model is left as it is.</summary>
    Task SaveAsync(string model, IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken cancellationToken);
}

/// <summary>What an index job still has to embed (<see cref="Missing"/>) and how many of the version's chunks were cache hits.</summary>
public sealed record PendingChunks(IReadOnlyList<PendingChunk> Missing, int CachedChunks);

/// <summary>One distinct chunk text to embed: its hash (the cache key) and the stored embedding input.</summary>
public sealed record PendingChunk(string ContentHash, string EmbedText);

public sealed record ChunkEmbedding(string ContentHash, ReadOnlyMemory<float> Vector);
