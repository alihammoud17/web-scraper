using Microsoft.Extensions.AI;

namespace Scraper.Application.Ai;

/// <summary>
/// Runs a query job on a worker (P17): one call to the ledger-wrapped embedding generator (so one <c>model_calls</c>
/// row per question) with <c>nomic-embed-text</c>'s question prefix. Questions are not cached: the embedding cache is for
/// chunk text (ADR 0020), and a question is user text that is rarely repeated.
/// </summary>
public sealed class EmbedQuery(IEmbeddingGenerator<string, Embedding<float>> generator, EmbeddingModel model)
{
    /// <summary><c>nomic-embed-text</c>'s task prefix for questions (chunks get <see cref="IndexVersion.DocumentPrefix"/>).</summary>
    public const string QueryPrefix = "search_query: ";

    public async Task<QueryEmbedding> ExecuteAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var vectors = await generator.GenerateAsync([QueryPrefix + text], cancellationToken: cancellationToken);
        if (vectors.Count != 1)
        {
            throw new InvalidOperationException($"The embedding model returned {vectors.Count} vectors for 1 input.");
        }
        var vector = vectors[0].Vector.ToArray();
        if (vector.Length != model.Dimensions)
        {
            throw new InvalidOperationException(
                $"The embedding model returned {vector.Length} dimensions, but Ai__Embedding__Dimensions is {model.Dimensions}.");
        }
        return new QueryEmbedding(model.Name, vector);
    }
}
