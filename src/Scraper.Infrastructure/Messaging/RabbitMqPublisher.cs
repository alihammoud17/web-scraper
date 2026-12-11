using RabbitMQ.Client;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// Publishes messages on one topology with publisher confirms: every publish waits until the broker has the message (and,
/// with <c>mandatory</c>, until it was routed to a queue), and throws otherwise. Messages are persistent and carry the
/// attempt (<c>x-attempt</c>) and, for a retry or a dead letter, the reason (<c>x-reason</c>). Used by the crawl and the
/// index queue, each with its own topology and channel. Query jobs (P17) add a correlation id and a reply-to queue; their
/// replies go through the default exchange (exchange "", routing key = the reply queue). Ask jobs (P18a) share the query
/// queue and say so in the AMQP <c>type</c>.
/// </summary>
public sealed class RabbitMqPublisher(RabbitMqConnection connection, RabbitMqTopology topology) : IAsyncDisposable
{
    public const string AttemptHeader = "x-attempt";
    public const string ReasonHeader = "x-reason";

    private readonly SemaphoreSlim _lock = new(1, 1);
    private IChannel? _channel;

    public RabbitMqTopology Topology => topology;

    public async Task PublishAsync(
        string exchange, string routingKey, byte[] body, string messageId, int attempt, string? reason, CancellationToken cancellationToken,
        string? correlationId = null, string? replyTo = null, string? type = null)
    {
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = messageId,
            CorrelationId = correlationId,
            ReplyTo = replyTo,
            Type = type,
            Headers = new Dictionary<string, object?> { [AttemptHeader] = attempt },
        };
        if (reason is not null)
        {
            properties.Headers[ReasonHeader] = reason;
        }

        // One channel, used by one publisher at a time; the confirm is awaited inside BasicPublishAsync.
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);
            await channel.BasicPublishAsync(exchange, routingKey, mandatory: true, properties, body, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }
        _lock.Dispose();
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }
        var amqp = await connection.GetAsync(cancellationToken);
        _channel = await amqp.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await topology.DeclareCoreAsync(_channel, cancellationToken);
        return _channel;
    }
}
