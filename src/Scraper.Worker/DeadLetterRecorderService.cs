using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Crawling;
using Scraper.Infrastructure.Messaging;

namespace Scraper.Worker;

/// <summary>
/// Consumes <c>crawl.dead</c>, <c>index.dead</c> (P16b) and <c>query.dead</c> (P17) and writes a <c>dead_letter_entries</c> row for every message,
/// whichever way it got there: a worker gave up (reason in <c>x-reason</c>) or the broker dead-lettered it (delivery
/// limit, rejection; reason in <c>x-death</c>). The table is the queryable list an operator retries from (ADR 0010,
/// ADR 0012).
/// </summary>
public sealed class DeadLetterRecorderService(
    RabbitMqConnection connection,
    RabbitMqTopology topology,
    [FromKeyedServices(RabbitMqTopology.IndexKey)] RabbitMqTopology indexTopology,
    [FromKeyedServices(RabbitMqTopology.QueryKey)] RabbitMqTopology queryTopology,
    IServiceScopeFactory scopes,
    ILoggerFactory loggers) : BackgroundService
{
    private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(5);

    private readonly ILogger _logger = loggers.CreateLogger<DeadLetterRecorderService>();
    private RabbitMqConsumer? _crawlConsumer;
    private RabbitMqConsumer? _indexConsumer;
    private RabbitMqConsumer? _queryConsumer;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var amqp = await connection.GetAsync(stoppingToken);
        _crawlConsumer = new RabbitMqConsumer(amqp, topology.DeadLetterQueue, loggers.CreateLogger<RabbitMqConsumer>());
        _indexConsumer = new RabbitMqConsumer(amqp, indexTopology.DeadLetterQueue, loggers.CreateLogger<RabbitMqConsumer>());
        _queryConsumer = new RabbitMqConsumer(amqp, queryTopology.DeadLetterQueue, loggers.CreateLogger<RabbitMqConsumer>());
        await Task.WhenAll(
            _crawlConsumer.StartAsync(topology.DeclareCoreAsync, (delivery, channel, ct) => HandleAsync(delivery, channel, RecordCrawlAsync, ct), stoppingToken),
            _indexConsumer.StartAsync(indexTopology.DeclareCoreAsync, (delivery, channel, ct) => HandleAsync(delivery, channel, RecordIndexAsync, ct), stoppingToken),
            _queryConsumer.StartAsync(queryTopology.DeclareCoreAsync, (delivery, channel, ct) => HandleAsync(delivery, channel, RecordQueryAsync, ct), stoppingToken));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var consumer in new[] { _crawlConsumer, _indexConsumer, _queryConsumer })
        {
            if (consumer is not null)
            {
                await consumer.StopAsync(TimeSpan.FromSeconds(5));
                await consumer.DisposeAsync();
            }
        }
        await base.StopAsync(cancellationToken);
    }

    /// <summary>Records a crawl task's dead letter; returns what the log line names.</summary>
    private static async Task<string> RecordCrawlAsync(ReadOnlyMemory<byte> body, string reason, RecordDeadLetter record, CancellationToken cancellationToken)
    {
        var message = RabbitMqTaskQueue.Deserialize(body);
        await record.ExecuteAsync(new DeadLetterNotice(message, reason), cancellationToken);
        return $"task {message.TaskId} {message.Url} after {message.Attempt} attempt(s)";
    }

    /// <summary>Records an index job's dead letter; returns what the log line names.</summary>
    private static async Task<string> RecordIndexAsync(ReadOnlyMemory<byte> body, string reason, RecordDeadLetter record, CancellationToken cancellationToken)
    {
        var message = RabbitMqIndexQueue.Deserialize(body);
        await record.ExecuteIndexAsync(new IndexDeadLetterNotice(message, reason), cancellationToken);
        return $"index job of version {message.DocumentVersionId} after {message.Attempt} attempt(s)";
    }

    /// <summary>Records a query job's dead letter; returns what the log line names.</summary>
    private static async Task<string> RecordQueryAsync(ReadOnlyMemory<byte> body, string reason, RecordDeadLetter record, CancellationToken cancellationToken)
    {
        var job = RabbitMqQueryClient.DeserializeJob(body);
        await record.ExecuteQueryAsync(new QueryDeadLetterNotice(job, reason), cancellationToken);
        return $"query job {job.Id}";
    }

    private async Task HandleAsync(
        BasicDeliverEventArgs delivery,
        IChannel channel,
        Func<ReadOnlyMemory<byte>, string, RecordDeadLetter, CancellationToken, Task<string>> recordAsync,
        CancellationToken cancellationToken)
    {
        var reason = DeadLetterReason.From(delivery.BasicProperties.Headers);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var what = await recordAsync(delivery.Body, reason, scope.ServiceProvider.GetRequiredService<RecordDeadLetter>(), cancellationToken);
            _logger.LogWarning("Recorded dead letter for {What}: {Reason}", what, reason);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
        }
        catch (System.Text.Json.JsonException exception)
        {
            // Nothing to record without an id; drop it rather than loop on it.
            _logger.LogError(exception, "Unreadable dead-lettered message {DeliveryTag}; dropping it", delivery.DeliveryTag);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Database briefly down: keep the message and try again later.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            _logger.LogWarning(exception, "Could not record dead letter {DeliveryTag}; retrying in {Pause}", delivery.DeliveryTag, PauseAfterFailure);
            await Task.Delay(PauseAfterFailure, CancellationToken.None);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, CancellationToken.None);
        }
    }
}
