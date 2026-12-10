using System.Text.Json;
using Scraper.Application.Crawling;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Publishes crawl task messages (confirmed, persistent; see <see cref="RabbitMqPublisher"/>) to the work queue, a retry
/// tier or the dead-letter exchange of the crawl topology.
/// </summary>
public sealed class RabbitMqTaskQueue(RabbitMqConnection connection, RabbitMqTopology topology) : ITaskQueue, IAsyncDisposable
{
    public const string AttemptHeader = RabbitMqPublisher.AttemptHeader;
    public const string ReasonHeader = RabbitMqPublisher.ReasonHeader;

    private readonly RabbitMqPublisher _publisher = new(connection, topology);

    public async Task PublishAsync(IReadOnlyList<CrawlTaskMessage> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        foreach (var message in messages)
        {
            await PublishAsync(topology.WorkExchange, RabbitMqTopology.TaskRoutingKey, message, reason: null, cancellationToken);
        }
    }

    /// <summary>The next attempt goes to the retry tier for <paramref name="delay"/> and returns to the work queue when it expires.</summary>
    public Task PublishRetryAsync(CrawlTaskMessage message, TimeSpan delay, string error, CancellationToken cancellationToken) =>
        PublishAsync(topology.RetryExchange, RabbitMqTopology.TierRoutingKey(delay), message.NextAttempt(), error, cancellationToken);

    /// <summary>Gives up on the task: it goes to the dead-letter queue, where the recorder writes the entry.</summary>
    public Task PublishDeadLetterAsync(CrawlTaskMessage message, string reason, CancellationToken cancellationToken) =>
        PublishAsync(topology.DeadLetterExchange, string.Empty, message, reason, cancellationToken);

    public ValueTask DisposeAsync() => _publisher.DisposeAsync();

    public static byte[] Serialize(CrawlTaskMessage message) => JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);

    public static CrawlTaskMessage Deserialize(ReadOnlyMemory<byte> body) =>
        JsonSerializer.Deserialize<CrawlTaskMessage>(body.Span, JsonSerializerOptions.Web)
            ?? throw new JsonException("Empty task message.");

    private Task PublishAsync(string exchange, string routingKey, CrawlTaskMessage message, string? reason, CancellationToken cancellationToken) =>
        _publisher.PublishAsync(exchange, routingKey, Serialize(message), $"{message.TaskId}:{message.Attempt}", message.Attempt, reason, cancellationToken);
}
