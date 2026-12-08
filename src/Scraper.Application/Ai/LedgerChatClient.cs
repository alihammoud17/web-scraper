using Microsoft.Extensions.AI;
using Scraper.Domain.Ai;

namespace Scraper.Application.Ai;

/// <summary>
/// Wraps the chat client so every call becomes one <c>model_calls</c> row: duration, tokens, cost and whether it
/// succeeded. A failed call is recorded too, then rethrown.
/// </summary>
public sealed class LedgerChatClient(IChatClient inner, IModelCallLedger ledger, string model, TimeProvider time)
    : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var call = new LedgerCall(ledger, time, ModelCallKind.Chat, options?.ModelId ?? model);
        ChatResponse response;
        try
        {
            response = await base.GetResponseAsync(messages, options, cancellationToken);
        }
        catch
        {
            await call.FailedAsync();
            throw;
        }
        await call.SucceededAsync(response.Usage, cancellationToken);
        return response;
    }

    /// <summary>Not used: answers are request-reply (ADR 0020), and refusing it leaves no call outside the ledger.</summary>
    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Streaming isn't used (answers are request-reply), so it isn't recorded in model_calls.");
}
