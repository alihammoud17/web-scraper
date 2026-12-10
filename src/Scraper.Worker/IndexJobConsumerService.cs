using System.Diagnostics;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Ai;
using Scraper.Application.Crawling;
using Scraper.Infrastructure.Messaging;

namespace Scraper.Worker;

/// <summary>
/// Consumes <c>index.tasks</c> (prefetch 1, manual ack) and runs <see cref="IndexVersion"/> for each embedding job, in its
/// own DI scope, with the same rules as <see cref="CrawlTaskConsumerService"/> (ADR 0012): ack after the last batch is
/// stored; Retry → the index retry tier, then ack; DeadLetter → <c>index.dlx</c>, then ack; unknown exception → nack
/// without requeue (the broker dead-letters it).
/// </summary>
public sealed class IndexJobConsumerService(
    RabbitMqConnection connection,
    [FromKeyedServices(RabbitMqTopology.IndexKey)] RabbitMqTopology topology,
    RabbitMqIndexQueue publisher,
    RetryOptions retry,
    IServiceScopeFactory scopes,
    IOptions<HostOptions> host,
    ILoggerFactory loggers) : BackgroundService
{
    private static readonly TimeSpan RequeuePause = TimeSpan.FromSeconds(2);

    private readonly ILogger _logger = loggers.CreateLogger<IndexJobConsumerService>();
    private RabbitMqConsumer? _consumer;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var amqp = await connection.GetAsync(stoppingToken);
        _consumer = new RabbitMqConsumer(amqp, topology.WorkQueue, loggers.CreateLogger<RabbitMqConsumer>());
        await _consumer.StartAsync(
            async (channel, ct) =>
            {
                await topology.DeclareCoreAsync(channel, ct);
                await topology.DeclareRetryTiersAsync(channel, retry.Delays, ct);
            },
            HandleAsync,
            stoppingToken);
        _logger.LogInformation("Consuming {Queue} (prefetch 1, manual ack)", topology.WorkQueue);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_consumer is not null)
        {
            await _consumer.StopAsync(host.Value.ShutdownTimeout - TimeSpan.FromSeconds(5));
            await _consumer.DisposeAsync();
        }
        await base.StopAsync(cancellationToken);
    }

    private async Task HandleAsync(BasicDeliverEventArgs delivery, IChannel channel, CancellationToken cancellationToken)
    {
        IndexJobMessage message;
        try
        {
            message = RabbitMqIndexQueue.Deserialize(delivery.Body);
        }
        catch (System.Text.Json.JsonException exception)
        {
            _logger.LogError(exception, "Unreadable index job {DeliveryTag}; rejecting it to the dead-letter queue", delivery.DeliveryTag);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
            return;
        }

        var started = Stopwatch.GetTimestamp();
        TaskDisposition disposition;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            disposition = await scope.ServiceProvider.GetRequiredService<IndexVersion>().HandleAsync(message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // shutdown deadline: leave it unacked; the stored batches stay, the redelivered job carries on
        }
#pragma warning disable CA1031 // An unexpected failure (a bug) must not crash the worker: reject the message instead.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            _logger.LogError(exception, "Index job for version {VersionId} failed unexpectedly; rejecting it to the dead-letter queue", message.DocumentVersionId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
            return;
        }

        try
        {
            switch (disposition)
            {
                case TaskDisposition.Retry retryLater:
                    await publisher.PublishRetryAsync(message, retryLater.Delay, retryLater.Error, CancellationToken.None);
                    _logger.LogInformation("Index job for version {VersionId} will retry in {Tier} (attempt {Next}): {Error}",
                        message.DocumentVersionId, RetryOptions.TierName(retryLater.Delay), message.Attempt + 1, retryLater.Error);
                    break;
                case TaskDisposition.DeadLetter deadLetter:
                    await publisher.PublishDeadLetterAsync(message, deadLetter.Reason, CancellationToken.None);
                    _logger.LogWarning("Index job for version {VersionId} dead-lettered: {Reason}", message.DocumentVersionId, deadLetter.Reason);
                    break;
                default:
                    _logger.LogInformation("Indexed version {VersionId} in {Elapsed} ms",
                        message.DocumentVersionId, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                    break;
            }
        }
#pragma warning disable CA1031 // If the retry/dead-letter publish fails, hand the message back instead of leaving it stuck unacked.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            _logger.LogWarning(exception, "Could not publish the outcome of the index job for version {VersionId}; requeueing it", message.DocumentVersionId);
            await Task.Delay(RequeuePause, CancellationToken.None); // a requeue doesn't count toward the delivery limit
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, CancellationToken.None);
            return;
        }
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
    }
}
