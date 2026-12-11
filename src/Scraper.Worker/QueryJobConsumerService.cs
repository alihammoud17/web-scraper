using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Ai;
using Scraper.Infrastructure.Messaging;

namespace Scraper.Worker;

/// <summary>
/// Consumes <c>query.tasks</c> (prefetch 1, manual ack, its own channel, so it runs beside crawl and index jobs) and
/// answers each query job (P17, ADR 0020) on its reply-to queue with the same correlation id:
/// <list type="bullet">
/// <item>past its deadline: acked and dropped, since the API has stopped waiting (not a failure);</item>
/// <item>embedded: the model and the vector are the reply, then ack;</item>
/// <item>failed: an error reply, so the API stops waiting at once, then the job goes to <c>query.dlx</c> with the error
/// as its reason (no retry: a delayed retry would answer nobody), then ack.</item>
/// </list>
/// A reply that can't be routed (the API instance is gone) is logged and the job acked.
/// </summary>
public sealed class QueryJobConsumerService(
    RabbitMqConnection connection,
    [FromKeyedServices(RabbitMqTopology.QueryKey)] RabbitMqTopology topology,
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<HostOptions> host,
    ILoggerFactory loggers) : BackgroundService
{
    private readonly ILogger _logger = loggers.CreateLogger<QueryJobConsumerService>();
    private readonly RabbitMqPublisher _publisher = new(connection, topology);
    private RabbitMqConsumer? _consumer;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var amqp = await connection.GetAsync(stoppingToken);
        _consumer = new RabbitMqConsumer(amqp, topology.WorkQueue, loggers.CreateLogger<RabbitMqConsumer>());
        await _consumer.StartAsync(topology.DeclareCoreAsync, HandleAsync, stoppingToken);
        _logger.LogInformation("Consuming {Queue} (prefetch 1, manual ack)", topology.WorkQueue);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_consumer is not null)
        {
            await _consumer.StopAsync(host.Value.ShutdownTimeout - TimeSpan.FromSeconds(5));
            await _consumer.DisposeAsync();
        }
        await _publisher.DisposeAsync();
        await base.StopAsync(cancellationToken);
    }

    private async Task HandleAsync(BasicDeliverEventArgs delivery, IChannel channel, CancellationToken cancellationToken)
    {
        QueryEmbeddingJob job;
        try
        {
            job = RabbitMqQueryClient.DeserializeJob(delivery.Body);
        }
        catch (JsonException exception)
        {
            _logger.LogError(exception, "Unreadable query job {DeliveryTag}; rejecting it to the dead-letter queue", delivery.DeliveryTag);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
            return;
        }

        if (time.GetUtcNow() > job.Deadline)
        {
            _logger.LogInformation("Query job {JobId} reached the worker after its deadline; dropped", job.Id);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
            return;
        }

        QueryEmbeddingReply reply;
        string? failure = null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var embedding = await scope.ServiceProvider.GetRequiredService<EmbedQuery>().ExecuteAsync(job.Text, cancellationToken);
            reply = new QueryEmbeddingReply(embedding.Model, embedding.Vector, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // shutdown deadline: left unacked; the redelivered job is dropped once past its deadline
        }
#pragma warning disable CA1031 // Any failure (Ollama down, a wrong vector size) is answered and recorded, never a crash.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            failure = $"{exception.GetType().Name}: {exception.Message}";
            _logger.LogWarning(exception, "Query job {JobId} failed", job.Id);
            reply = new QueryEmbeddingReply(null, null, failure);
        }

        await TryReplyAsync(delivery.BasicProperties, job, reply);
        if (failure is not null)
        {
            try
            {
                await _publisher.PublishAsync(
                    topology.DeadLetterExchange, string.Empty, delivery.Body.ToArray(), job.Id.ToString(), attempt: 1, failure, CancellationToken.None);
            }
#pragma warning disable CA1031 // The broker dead-letters a rejected job too (without the reason).
            catch (Exception exception)
#pragma warning restore CA1031
            {
                _logger.LogWarning(exception, "Could not dead-letter query job {JobId} with its reason; rejecting it", job.Id);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
                return;
            }
        }
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, CancellationToken.None);
    }

    private async Task TryReplyAsync(IReadOnlyBasicProperties request, QueryEmbeddingJob job, QueryEmbeddingReply reply)
    {
        if (string.IsNullOrEmpty(request.ReplyTo))
        {
            _logger.LogWarning("Query job {JobId} has no reply-to queue; nothing to answer", job.Id);
            return;
        }
        try
        {
            await _publisher.PublishAsync(
                exchange: string.Empty, request.ReplyTo, JsonSerializer.SerializeToUtf8Bytes(reply, JsonSerializerOptions.Web),
                job.Id.ToString(), attempt: 1, reason: null, CancellationToken.None, correlationId: request.CorrelationId);
        }
#pragma warning disable CA1031 // The API instance that asked is gone (its reply queue with it): nobody to answer.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            _logger.LogWarning(exception, "Could not reply to query job {JobId} on {ReplyTo}", job.Id, request.ReplyTo);
        }
    }
}
