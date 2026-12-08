using Microsoft.Extensions.AI;
using Scraper.Domain.Ai;

namespace Scraper.Application.Ai;

/// <summary>Wraps the embedding generator so every call becomes one <c>model_calls</c> row (see <see cref="LedgerChatClient"/>).</summary>
public sealed class LedgerEmbeddingGenerator(
    IEmbeddingGenerator<string, Embedding<float>> inner, IModelCallLedger ledger, string model, TimeProvider time)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var call = new LedgerCall(ledger, time, ModelCallKind.Embed, options?.ModelId ?? model);
        GeneratedEmbeddings<Embedding<float>> embeddings;
        try
        {
            embeddings = await base.GenerateAsync(values, options, cancellationToken);
        }
        catch
        {
            await call.FailedAsync();
            throw;
        }
        await call.SucceededAsync(embeddings.Usage, cancellationToken);
        return embeddings;
    }
}

/// <summary>One call being timed, written to the ledger when it ends. Shared by the two decorators.</summary>
internal sealed class LedgerCall(IModelCallLedger ledger, TimeProvider time, ModelCallKind kind, string model)
{
    private readonly DateTimeOffset _calledAt = time.GetUtcNow();
    private readonly long _started = time.GetTimestamp();

    public Task SucceededAsync(UsageDetails? usage, CancellationToken cancellationToken)
    {
        var input = usage?.InputTokenCount;
        var output = kind == ModelCallKind.Embed ? 0 : usage?.OutputTokenCount; // embeddings produce no output tokens
        return WriteAsync(input, output, ModelPrices.Cost(model, input, output), succeeded: true, cancellationToken);
    }

    // CancellationToken.None: a call cancelled by shutdown may still have been paid for, so its row is written anyway.
    public Task FailedAsync() => WriteAsync(null, null, null, succeeded: false, CancellationToken.None);

    private Task WriteAsync(long? input, long? output, decimal? cost, bool succeeded, CancellationToken cancellationToken) =>
        ledger.RecordAsync(
            ModelCall.Record(kind, model, _calledAt, time.GetElapsedTime(_started), input, output, cost, succeeded),
            cancellationToken);
}
