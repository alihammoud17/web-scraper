using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Scraper.Application.Search;
using Scraper.Domain.Content;

namespace Scraper.Application.Ai;

/// <summary>
/// Runs an ask job on a worker (P18a, ADR 0020): embed the question (<see cref="EmbedQuery"/>), retrieve the hybrid
/// candidates (<see cref="IChunkRetriever"/>), drop the chunks without a licence (they are never sent to the model;
/// compliance gate point 3), then:
/// <list type="number">
/// <item><b>distance gate</b>: if no candidate is within <see cref="MaxDistance"/> of the question (smallest cosine
/// distance, not the first fused hit's), refuse without a model call;</item>
/// <item>fuse (<see cref="RankFusion"/>) and pick <see cref="Excerpts"/> excerpts (<see cref="SourceMix"/>);</item>
/// <item>one chat call (<see cref="AskPrompt"/>; no tools, no thinking, at most <c>Ask__MaxOutputTokens</c>), recorded in
/// <c>model_calls</c> by the ledger-wrapped client;</item>
/// <item>the server's <see cref="CitationCheck"/>.</item>
/// </list>
/// A reply that is cut off or isn't the expected JSON throws: the job gets an error reply and is dead-lettered. No repair
/// call (a second paid call for a rare failure).
/// </summary>
public sealed class AnswerQuestion(EmbedQuery embed, IChunkRetriever retriever, IChatClient chat, AskOptions options)
{
    /// <summary>How many excerpts the model gets.</summary>
    public const int Excerpts = 6;

    /// <summary>
    /// The distance gate (cosine distance, <c>nomic-embed-text</c>), about halfway across the gap measured on the
    /// 2026-12-09 crawl (P18a plan, Changes): 10 on-topic questions were closest at 0.146–0.308, 6 off-topic ones (an
    /// injection attempt among them) at 0.360–0.440. P19 may adjust it.
    /// </summary>
    public const double MaxDistance = 0.33;

    public async Task<AskAnswer> ExecuteAsync(AskJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        var embedding = await embed.ExecuteAsync(job.Text, cancellationToken);
        var candidates = await retriever.RetrieveAsync(job.Text, embedding, job.Site, ChunkerKind.Structure, cancellationToken);
        var licensed = candidates.Where(c => c.Licence is not null).ToDictionary(c => c.ChunkId);

        var closest = licensed.Values.Min(c => c.VectorDistance);
        if (closest is null)
        {
            return Refused("Nothing in the sources matches the question.");
        }
        if (closest > MaxDistance)
        {
            return Refused(string.Create(CultureInfo.InvariantCulture,
                $"The closest excerpt (distance {closest:0.###}) is farther than {MaxDistance}: the sources probably don't cover the question."));
        }

        var fused = RankFusion.Merge([.. licensed.Values.Select(c => c.Ranked)], licensed.Count)
            .Select(f => licensed[f.Chunk.ChunkId]).ToList();
        var excerpts = SourceMix.Pick(fused, Excerpts, job.Site, MaxDistance);

        // Thinking off: Claude Haiku 5.5 thinks by default and its thinking counts toward the output limit (it used all
        // 1,000 tokens on a forum question and returned no text). The answer only restates numbered excerpts.
        var chatOptions = new ChatOptions
        {
            MaxOutputTokens = options.MaxOutputTokens,
            Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None },
        };
        var response = await chat.GetResponseAsync(AskPrompt.Build(job.Text, excerpts), chatOptions, cancellationToken);
        if (response.FinishReason == ChatFinishReason.Length)
        {
            throw new InvalidOperationException(
                $"The answer was cut off at Ask__MaxOutputTokens ({options.MaxOutputTokens}): {Truncate(response.Text)}");
        }
        var reply = Parse(response.Text);
        var model = response.ModelId ?? chat.GetService<ChatClientMetadata>()?.DefaultModelId;
        return CitationCheck.Evaluate(reply.Answer!, reply.NotInSources, excerpts, model);
    }

    private static AskAnswer Refused(string reason) => new(AskStatus.Refused, string.Empty, [], null, reason);

    /// <summary>The JSON object of the reply; code fences or text around it are ignored.</summary>
    private static ModelReply Parse(string text)
    {
        var start = text.IndexOf('{', StringComparison.Ordinal);
        var end = text.LastIndexOf('}');
        ModelReply? reply = null;
        if (start >= 0 && end > start)
        {
            try
            {
                reply = JsonSerializer.Deserialize<ModelReply>(text.AsSpan(start, end - start + 1), JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
            }
        }
        return reply is { Answer.Length: > 0 }
            ? reply
            : throw new InvalidOperationException($"The model's reply isn't the expected JSON: {Truncate(text)}");
    }

    private static string Truncate(string text) => text.Length <= 200 ? text : text[..200] + "…";

    private sealed record ModelReply(string? Answer, bool NotInSources);
}
