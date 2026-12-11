using Microsoft.Extensions.AI;
using Scraper.Application.Ai;
using Scraper.Domain.Ai;

namespace Scraper.Application.Tests;

/// <summary>Query jobs (P17): the question prefix, one ledger row per question, and the vector size check.</summary>
public class EmbedQueryTests
{
    private const string Model = "nomic-embed-text";

    private readonly List<ModelCall> _ledger = [];
    private readonly List<string> _inputs = [];

    [Fact]
    public async Task A_question_is_embedded_once_with_the_query_prefix_and_written_to_the_ledger()
    {
        var embedding = await Embed(size: 4).ExecuteAsync("how do I use withCredentials?", CancellationToken.None);

        Assert.Equal(["search_query: how do I use withCredentials?"], _inputs);
        Assert.Equal((Model, 4), (embedding.Model, embedding.Vector.Length));
        var call = Assert.Single(_ledger);
        Assert.Equal((ModelCallKind.Embed, Model, true, false), (call.Kind, call.Model, call.Succeeded, call.CacheHit));
    }

    [Fact]
    public async Task A_vector_of_the_wrong_size_throws()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Embed(size: 3).ExecuteAsync("jenkins", CancellationToken.None));

        Assert.Contains("Ai__Embedding__Dimensions is 4", error.Message, StringComparison.Ordinal);
    }

    private EmbedQuery Embed(int size) => new(
        new LedgerEmbeddingGenerator(new FakeGenerator(_inputs, size), new ListLedger(_ledger), Model, TimeProvider.System),
        new EmbeddingModel(Model, Dimensions: 4));

    private sealed class FakeGenerator(List<string> inputs, int size) : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            var batch = values.ToList();
            inputs.AddRange(batch);
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(batch.Select(_ => new Embedding<float>(new float[size]))));
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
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
