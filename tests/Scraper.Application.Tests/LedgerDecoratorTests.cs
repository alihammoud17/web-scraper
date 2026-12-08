using Microsoft.Extensions.AI;
using Scraper.Application.Ai;
using Scraper.Domain.Ai;

namespace Scraper.Application.Tests;

public class LedgerDecoratorTests
{
    private readonly List<ModelCall> _calls = [];

    private sealed class ListLedger(List<ModelCall> calls) : IModelCallLedger
    {
        public Task RecordAsync(ModelCall call, CancellationToken cancellationToken)
        {
            calls.Add(call);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeChat(Func<ChatResponse> respond) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(respond());

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("not used");

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }

    private sealed class FakeEmbeddings(Func<GeneratedEmbeddings<Embedding<float>>> generate) : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(generate());

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }

    private LedgerChatClient Chat(Func<ChatResponse> respond) =>
        new(new FakeChat(respond), new ListLedger(_calls), "claude-haiku-5-5", TimeProvider.System);

    [Fact]
    public async Task A_chat_call_is_recorded_with_tokens_and_cost()
    {
        var chat = Chat(() => new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok"))
        {
            Usage = new UsageDetails { InputTokenCount = 1_000, OutputTokenCount = 100 },
        });

        var response = await chat.GetResponseAsync("hi");

        Assert.Equal("ok", response.Text);
        var call = Assert.Single(_calls);
        Assert.Equal(ModelCallKind.Chat, call.Kind);
        Assert.Equal("claude-haiku-5-5", call.Model);
        Assert.Equal(1_000, call.InputTokens);
        Assert.Equal(100, call.OutputTokens);
        Assert.Equal(0.00015m, call.CostUsd); // 1,000 × 0.10 + 100 × 0.50, per million
        Assert.True(call.DurationMs >= 0);
        Assert.True(call.Succeeded);
        Assert.False(call.CacheHit);
    }

    [Fact]
    public async Task A_failed_call_is_recorded_then_rethrown()
    {
        var chat = Chat(() => throw new HttpRequestException("provider down"));

        await Assert.ThrowsAsync<HttpRequestException>(() => chat.GetResponseAsync("hi"));

        var call = Assert.Single(_calls);
        Assert.False(call.Succeeded);
        Assert.Null(call.CostUsd);
    }

    [Fact]
    public void Streaming_is_refused()
    {
        var chat = Chat(() => new ChatResponse());

        Assert.Throws<NotSupportedException>(() => chat.GetStreamingResponseAsync("hi"));
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task An_embedding_call_is_recorded_as_free()
    {
        var generator = new LedgerEmbeddingGenerator(
            new FakeEmbeddings(() => new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(new float[768])])
            {
                Usage = new UsageDetails { InputTokenCount = 12 },
            }),
            new ListLedger(_calls), "nomic-embed-text", TimeProvider.System);

        var embeddings = await generator.GenerateAsync(["search_document: text"]);

        Assert.Single(embeddings);
        var call = Assert.Single(_calls);
        Assert.Equal(ModelCallKind.Embed, call.Kind);
        Assert.Equal(12, call.InputTokens);
        Assert.Equal(0m, call.CostUsd);
        Assert.True(call.Succeeded);
    }
}
