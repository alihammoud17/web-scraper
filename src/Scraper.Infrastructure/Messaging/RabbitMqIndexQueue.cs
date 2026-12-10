using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Application.Ai;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Publishes embedding jobs (confirmed, persistent; see <see cref="RabbitMqPublisher"/>) on the index topology
/// (<c>index.tasks</c>, its retry tiers and <c>index.dlx</c>): the same rules as crawl tasks (ADR 0012), on their own queues.
/// </summary>
public sealed class RabbitMqIndexQueue(RabbitMqConnection connection, [FromKeyedServices(RabbitMqTopology.IndexKey)] RabbitMqTopology topology)
    : IIndexQueue, IAsyncDisposable
{
    private readonly RabbitMqPublisher _publisher = new(connection, topology);

    public async Task PublishAsync(IReadOnlyList<IndexJobMessage> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        foreach (var message in messages)
        {
            await PublishAsync(topology.WorkExchange, RabbitMqTopology.TaskRoutingKey, message, reason: null, cancellationToken);
        }
    }

    public Task PublishRetryAsync(IndexJobMessage message, TimeSpan delay, string error, CancellationToken cancellationToken) =>
        PublishAsync(topology.RetryExchange, RabbitMqTopology.TierRoutingKey(delay), message.NextAttempt(), error, cancellationToken);

    public Task PublishDeadLetterAsync(IndexJobMessage message, string reason, CancellationToken cancellationToken) =>
        PublishAsync(topology.DeadLetterExchange, string.Empty, message, reason, cancellationToken);

    public ValueTask DisposeAsync() => _publisher.DisposeAsync();

    public static IndexJobMessage Deserialize(ReadOnlyMemory<byte> body) =>
        JsonSerializer.Deserialize<IndexJobMessage>(body.Span, JsonSerializerOptions.Web)
            ?? throw new JsonException("Empty index job message.");

    private Task PublishAsync(string exchange, string routingKey, IndexJobMessage message, string? reason, CancellationToken cancellationToken) =>
        _publisher.PublishAsync(
            exchange, routingKey, JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web),
            $"index:{message.DocumentVersionId}:{message.Attempt}", message.Attempt, reason, cancellationToken);
}
