using Microsoft.Extensions.AI;
using Scraper.Application.Crawling;
using Scraper.Domain.Ai;

namespace Scraper.Application.Ai;

/// <summary>
/// Runs one index job (ADR 0020): embeds the chunks of a document version that aren't in the cache yet, in batches, and
/// stores each batch as soon as it is embedded. Every model call goes through the ledger-wrapped generator (one
/// <c>model_calls</c> row per batch); cache hits make no call and are recorded as one free row. A job cut off halfway
/// keeps its stored batches, so the redelivered job carries on from there. A job stores at most
/// <see cref="MaxBatchesPerJob"/> batches, then publishes a continuation for the same version and returns: the cache makes
/// it start where this one stopped, and no job runs near RabbitMQ's 30-minute consumer timeout (the largest jenkins.io
/// page took 29.6 minutes as one job, P16b). Failures follow the crawl rules (ADR 0012):
/// transient → retry tier, then dead letter; unknown (a bug, a wrong vector size) → thrown, and the consumer rejects it.
/// </summary>
public sealed class IndexVersion(
    IEmbeddingStore store,
    IEmbeddingGenerator<string, Embedding<float>> generator,
    IModelCallLedger ledger,
    IIndexQueue queue,
    EmbeddingModel model,
    RetryPolicy policy,
    IFailureClassifier failures,
    TimeProvider time)
{
    /// <summary>Chunks per embedding call.</summary>
    public const int BatchSize = 32;

    /// <summary>Batches one job stores before it hands the rest to a continuation (about 8 minutes on a CPU Ollama).</summary>
    public const int MaxBatchesPerJob = 64;

    /// <summary><c>nomic-embed-text</c>'s task prefix for documents (questions get <see cref="EmbedQuery.QueryPrefix"/>).</summary>
    public const string DocumentPrefix = "search_document: ";

    public async Task<TaskDisposition> HandleAsync(IndexJobMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        try
        {
            await IndexAsync(message.DocumentVersionId, cancellationToken);
            return TaskDisposition.Ack;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            var kind = failures.Classify(exception);
            if (kind == FailureKind.Unknown)
            {
                throw;
            }
            return policy.DecideFailure($"{exception.GetType().Name}: {exception.Message}", kind == FailureKind.Transient, message.Attempt) switch
            {
                TaskDecision.Retry retry => new TaskDisposition.Retry(retry.Delay, retry.Error),
                TaskDecision.DeadLetter deadLetter => new TaskDisposition.DeadLetter(deadLetter.Reason),
                var other => throw new InvalidOperationException($"Unexpected decision {other}."),
            };
        }
    }

    private async Task IndexAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var pending = await store.GetPendingAsync(versionId, model.Name, cancellationToken);
        if (pending.CachedChunks > 0)
        {
            await ledger.RecordAsync(
                ModelCall.Record(ModelCallKind.Embed, model.Name, time.GetUtcNow(), TimeSpan.Zero, 0, 0, 0m, succeeded: true, cacheHit: true),
                cancellationToken);
        }

        foreach (var batch in pending.Missing.Take(MaxBatchesPerJob * BatchSize).Chunk(BatchSize))
        {
            var vectors = await generator.GenerateAsync([.. batch.Select(c => DocumentPrefix + c.EmbedText)], cancellationToken: cancellationToken);
            if (vectors.Count != batch.Length)
            {
                throw new InvalidOperationException($"The embedding model returned {vectors.Count} vectors for {batch.Length} inputs.");
            }
            var embeddings = batch.Zip(vectors, (chunk, vector) => new ChunkEmbedding(chunk.ContentHash, vector.Vector)).ToList();
            if (embeddings.Find(e => e.Vector.Length != model.Dimensions) is { } wrong)
            {
                throw new InvalidOperationException(
                    $"The embedding model returned {wrong.Vector.Length} dimensions, but Ai__Embedding__Dimensions is {model.Dimensions}.");
            }
            await store.SaveAsync(model.Name, embeddings, cancellationToken);
        }

        if (pending.Missing.Count > MaxBatchesPerJob * BatchSize)
        {
            // Published (confirmed) before this job is acked: if it is lost with the worker, this job is redelivered instead.
            await queue.PublishAsync([new IndexJobMessage(versionId, Attempt: 1)], cancellationToken);
        }
    }
}
