using Microsoft.Extensions.AI;
using Scraper.Application.Ai;
using Scraper.Application.Search;
using Scraper.Domain.Content;
using static Scraper.Application.Tests.AskTestData;

namespace Scraper.Application.Tests;

/// <summary>
/// The ask use case (P18a) with a fake retriever and a fake chat client: the distance gate refuses without a model call,
/// unlicensed chunks are never sent, one call without tools, the reply checked by the server.
/// </summary>
public class AnswerQuestionTests
{
    private readonly FakeChat _chat = new();
    private readonly List<ChunkerKind> _chunkers = [];
    private List<RetrievedChunk> _candidates = [];

    [Fact]
    public async Task Too_far_is_refused_by_the_gate_without_a_model_call()
    {
        _candidates = [Chunk("a", distance: 0.5, vectorPosition: 1), Chunk("b", distance: null, keywordPosition: 1)];

        var answer = await AskAsync();

        Assert.Equal(AskStatus.Refused, answer.Status);
        Assert.Null(answer.Model);
        Assert.Equal("The closest excerpt (distance 0.5) is farther than 0.33: the sources probably don't cover the question.", answer.Reason);
        Assert.Empty(_chat.Calls);
    }

    [Fact]
    public async Task No_candidates_is_refused_without_a_model_call()
    {
        var answer = await AskAsync();

        Assert.Equal((AskStatus.Refused, "Nothing in the sources matches the question."), (answer.Status, answer.Reason));
        Assert.Empty(_chat.Calls);
    }

    [Fact]
    public async Task Chunks_without_a_licence_are_never_sent_and_never_open_the_gate()
    {
        _candidates = [Chunk("unlicensed", site: "artifacthub", distance: 0.01, licence: null, vectorPosition: 1)];

        var answer = await AskAsync();

        Assert.Equal(AskStatus.Refused, answer.Status);
        Assert.Empty(_chat.Calls);
    }

    [Fact]
    public async Task Within_the_gate_one_call_without_tools_gets_the_fused_excerpts_and_its_reply_is_checked()
    {
        _candidates =
        [
            Chunk("keyword", distance: null, keywordPosition: 1),
            Chunk("both", distance: 0.2, keywordPosition: 2, vectorPosition: 1),
            Chunk("secret", site: "artifacthub", distance: 0.1, licence: null, vectorPosition: 2),
        ];
        _chat.Reply = """{"answer": "Use `withCredentials` [1]. Bind it first [2].", "notInSources": false}""";

        var answer = await AskAsync();

        var call = Assert.Single(_chat.Calls);
        Assert.Null(call.Options!.Tools);
        Assert.Equal(600, call.Options.MaxOutputTokens);
        Assert.Equal(ReasoningEffort.None, call.Options.Reasoning?.Effort); // thinking off
        var user = call.Messages[1].Text;
        Assert.StartsWith("<excerpt n=\"1\" site=\"jenkins-io\" title=\"Title both\"", user, StringComparison.Ordinal); // fused first
        Assert.Contains("<excerpt n=\"2\" site=\"jenkins-io\" title=\"Title keyword\"", user, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", user, StringComparison.Ordinal);
        Assert.Equal((AskStatus.Grounded, "claude-haiku-5-5"), (answer.Status, answer.Model));
        Assert.Equal([Id("both"), Id("keyword")], answer.Citations.Select(c => c.ChunkId));
        Assert.Equal([ChunkerKind.Structure], _chunkers); // the sentence windows are only searched by the evaluation
    }

    [Fact]
    public async Task The_models_not_in_sources_flag_is_a_refusal()
    {
        _candidates = [Chunk("a", vectorPosition: 1)];
        _chat.Reply = """{"answer": "I only answer Jenkins and CI/CD questions from the sources.", "notInSources": true}""";

        var answer = await AskAsync();

        Assert.Equal((AskStatus.Refused, "claude-haiku-5-5"), (answer.Status, answer.Model));
        Assert.Single(_chat.Calls);
    }

    [Fact]
    public async Task A_reply_in_a_code_fence_is_read()
    {
        _candidates = [Chunk("a", vectorPosition: 1)];
        _chat.Reply = "```json\n{\"answer\": \"Yes [1].\", \"notInSources\": false}\n```";

        Assert.Equal(AskStatus.Grounded, (await AskAsync()).Status);
    }

    [Theory]
    [InlineData("Sure! Here is the answer.")]
    [InlineData("""{"answer": "", "notInSources": false}""")]
    [InlineData("""{"answer": "cut off""")]
    public async Task An_unreadable_reply_throws(string reply)
    {
        _candidates = [Chunk("a", vectorPosition: 1)];
        _chat.Reply = reply;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(AskAsync);

        Assert.StartsWith("The model's reply isn't the expected JSON", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reply_cut_off_at_the_token_limit_throws()
    {
        _candidates = [Chunk("a", vectorPosition: 1)];
        _chat.Reply = """{"answer": "Yes [1].", "notInSources": false}""";
        _chat.FinishReason = ChatFinishReason.Length;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(AskAsync);

        Assert.Contains("Ask__MaxOutputTokens (600)", error.Message, StringComparison.Ordinal);
    }

    private Task<AskAnswer> AskAsync() =>
        new AnswerQuestion(new EmbedQuery(new FakeEmbeddings(), new EmbeddingModel("nomic-embed-text", 2)),
                new FakeRetriever(() => _candidates, _chunkers), _chat, new AskOptions())
            .ExecuteAsync(new AskJob(Guid.CreateVersion7(), "How do I use credentials?", null, DateTimeOffset.UtcNow.AddMinutes(1)),
                CancellationToken.None);

    private sealed class FakeRetriever(Func<List<RetrievedChunk>> candidates, List<ChunkerKind> chunkers) : IChunkRetriever
    {
        public Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(
            string text, QueryEmbedding? embedding, string? siteId, ChunkerKind chunker, CancellationToken cancellationToken)
        {
            chunkers.Add(chunker);
            return Task.FromResult<IReadOnlyList<RetrievedChunk>>(candidates());
        }
    }

    private sealed class FakeChat : IChatClient
    {
        public List<(List<ChatMessage> Messages, ChatOptions? Options)> Calls { get; } = [];

        public string Reply { get; set; } = string.Empty;

        public ChatFinishReason FinishReason { get; set; } = ChatFinishReason.Stop;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls.Add(([.. messages], options));
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, Reply))
            {
                ModelId = "claude-haiku-5-5",
                FinishReason = FinishReason,
            });
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("not used");

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }

    private sealed class FakeEmbeddings : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(new float[] { 1, 0 })]));

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
