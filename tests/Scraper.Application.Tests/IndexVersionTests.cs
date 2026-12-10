using Microsoft.Extensions.AI;
using Scraper.Application.Ai;
using Scraper.Application.Crawling;
using Scraper.Domain.Ai;

namespace Scraper.Application.Tests;

public class IndexVersionTests
{
    private const int Dimensions = 4;
    private static readonly Guid VersionId = Guid.CreateVersion7();

    private readonly FakeEmbeddingStore _store = new();
    private readonly FakeGenerator _generator = new();
    private readonly List<ModelCall> _ledger = [];
    private readonly List<IndexJobMessage> _continuations = [];

    [Fact]
    public async Task An_unchanged_chunk_is_not_embedded_again()
    {
        _store.Chunks.AddRange([("h1", "first"), ("h2", "second"), ("h3", "third")]);
        _store.Saved["h1"] = new float[Dimensions];
        _store.Saved["h3"] = new float[Dimensions];

        var disposition = await Index().HandleAsync(new IndexJobMessage(VersionId, 1), CancellationToken.None);

        Assert.Same(TaskDisposition.Ack, disposition);
        var call = Assert.Single(_generator.Calls);
        Assert.Equal(["search_document: second"], call);
        Assert.Equal(["h1", "h2", "h3"], _store.Saved.Keys.Order());
        var hit = Assert.Single(_ledger); // the generator here is unwrapped, so the only ledger row is the cache hit
        Assert.True(hit.CacheHit);
        Assert.Equal((ModelCallKind.Embed, 0m, 0L), (hit.Kind, hit.CostUsd, hit.InputTokens));
    }

    [Fact]
    public async Task Misses_are_embedded_in_batches_and_each_batch_is_stored()
    {
        _store.Chunks.AddRange(Enumerable.Range(0, 70).Select(i => ($"h{i}", $"text {i}")));

        await Index().HandleAsync(new IndexJobMessage(VersionId, 1), CancellationToken.None);

        Assert.Equal([32, 32, 6], _generator.Calls.Select(c => c.Count));
        Assert.Equal(3, _store.Saves);
        Assert.Equal(70, _store.Saved.Count);
        Assert.Empty(_ledger); // no cache hits, no free row
    }

    [Fact]
    public async Task A_long_version_stops_after_the_batch_limit_and_hands_the_rest_to_a_continuation()
    {
        var limit = IndexVersion.MaxBatchesPerJob * IndexVersion.BatchSize;
        _store.Chunks.AddRange(Enumerable.Range(0, limit + 50).Select(i => ($"h{i}", $"text {i}")));

        Assert.Same(TaskDisposition.Ack, await Index().HandleAsync(new IndexJobMessage(VersionId, 3), CancellationToken.None));

        Assert.Equal(IndexVersion.MaxBatchesPerJob, _generator.Calls.Count);
        Assert.Equal(limit, _store.Saved.Count);
        Assert.Equal(new IndexJobMessage(VersionId, 1), Assert.Single(_continuations)); // a fresh job, attempt 1

        await Index().HandleAsync(Assert.Single(_continuations), CancellationToken.None);

        Assert.Equal(limit + 50, _store.Saved.Count); // the continuation embeds only the rest
        Assert.Single(_continuations);                // and needs none of its own
    }

    [Fact]
    public async Task A_version_with_every_chunk_cached_makes_no_model_call()
    {
        _store.Chunks.Add(("h1", "first"));
        _store.Saved["h1"] = new float[Dimensions];

        Assert.Same(TaskDisposition.Ack, await Index().HandleAsync(new IndexJobMessage(VersionId, 1), CancellationToken.None));
        Assert.Empty(_generator.Calls);
    }

    [Fact]
    public async Task Ollama_down_is_retried_through_the_tiers_then_dead_lettered()
    {
        _store.Chunks.Add(("h1", "first"));
        _generator.Throws = new HttpRequestException("Connection refused (ollama:11434)");
        var options = RetryOptions.Default;

        for (var attempt = 1; attempt < options.MaxAttempts; attempt++)
        {
            var retry = Assert.IsType<TaskDisposition.Retry>(await Index().HandleAsync(new IndexJobMessage(VersionId, attempt), CancellationToken.None));
            Assert.Equal(options.Delays[Math.Min(attempt - 1, options.Delays.Count - 1)], retry.Delay);
        }
        var dead = Assert.IsType<TaskDisposition.DeadLetter>(
            await Index().HandleAsync(new IndexJobMessage(VersionId, options.MaxAttempts), CancellationToken.None));
        Assert.Contains("Connection refused", dead.Reason, StringComparison.Ordinal);
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task A_vector_of_the_wrong_size_is_a_bug_and_is_thrown()
    {
        _store.Chunks.Add(("h1", "first"));
        _generator.Size = Dimensions + 1;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Index().HandleAsync(new IndexJobMessage(VersionId, 1), CancellationToken.None));
        Assert.Empty(_store.Saved);
    }

    private IndexVersion Index() => new(
        _store, _generator, new ListLedger(_ledger), new ListQueue(_continuations), new EmbeddingModel("nomic-embed-text", Dimensions),
        new RetryPolicy(RetryOptions.Default), new CrawlFakes.FakeClassifier(), TimeProvider.System);

    private sealed class FakeEmbeddingStore : IEmbeddingStore
    {
        public List<(string Hash, string Text)> Chunks { get; } = [];

        public Dictionary<string, float[]> Saved { get; } = [];

        public int Saves { get; private set; }

        public Task<PendingChunks> GetPendingAsync(Guid documentVersionId, string model, CancellationToken cancellationToken) =>
            Task.FromResult(new PendingChunks(
                [.. Chunks.Where(c => !Saved.ContainsKey(c.Hash)).Select(c => new PendingChunk(c.Hash, c.Text))],
                Chunks.Count(c => Saved.ContainsKey(c.Hash))));

        public Task SaveAsync(string model, IReadOnlyList<ChunkEmbedding> embeddings, CancellationToken cancellationToken)
        {
            Saves++;
            foreach (var embedding in embeddings)
            {
                Saved.TryAdd(embedding.ContentHash, embedding.Vector.ToArray());
            }
            return Task.CompletedTask;
        }
    }

    private sealed class FakeGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public List<List<string>> Calls { get; } = [];

        public Exception? Throws { get; set; }

        public int Size { get; set; } = Dimensions;

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (Throws is not null)
            {
                throw Throws;
            }
            var inputs = values.ToList();
            Calls.Add(inputs);
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(inputs.Select(_ => new Embedding<float>(new float[Size]))));
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }

    private sealed class ListQueue(List<IndexJobMessage> published) : IIndexQueue
    {
        public Task PublishAsync(IReadOnlyList<IndexJobMessage> messages, CancellationToken cancellationToken)
        {
            published.AddRange(messages);
            return Task.CompletedTask;
        }
    }

    private sealed class ListLedger(List<ModelCall> calls) : IModelCallLedger
    {
        public Task RecordAsync(ModelCall call, CancellationToken cancellationToken)
        {
            calls.Add(call);
            return Task.CompletedTask;
        }
    }
}
