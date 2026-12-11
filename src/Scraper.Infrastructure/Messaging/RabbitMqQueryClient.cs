using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Ai;

namespace Scraper.Infrastructure.Messaging;

/// <summary>
/// The API's side of query-time request-reply (P17, ADR 0020). Each request is a <see cref="QueryEmbeddingJob"/> on
/// <c>query.tasks</c> (confirmed) whose correlation id is the job's id and whose reply-to is this instance's reply queue:
/// <c>query.reply.&lt;guid&gt;</c>, exclusive and auto-delete (it goes when this API instance goes), consumed with
/// auto-ack. The reply completes the waiting request; a reply nobody waits for any more (it came after the timeout) is
/// dropped. Whatever goes wrong (no reply in <c>ModelJobs__ReplyTimeoutSeconds</c>, an error reply, the broker down),
/// the answer is null and the caller carries on without the vector.
/// </summary>
public sealed class RabbitMqQueryClient(
    RabbitMqConnection connection,
    [FromKeyedServices(RabbitMqTopology.QueryKey)] RabbitMqTopology topology,
    IOptions<ModelJobOptions> options,
    TimeProvider time,
    ILogger<RabbitMqQueryClient> logger) : IQueryEmbedder, IAsyncDisposable
{
    private readonly RabbitMqPublisher _publisher = new(connection, topology);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<QueryEmbeddingReply>> _pending = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _replyQueue = $"{topology.WorkExchange}.reply.{Guid.NewGuid():N}";
    private IChannel? _replyChannel;

    public async Task<QueryEmbedding?> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var timeout = TimeSpan.FromSeconds(options.Value.ReplyTimeoutSeconds);
        var job = new QueryEmbeddingJob(Guid.CreateVersion7(), text, time.GetUtcNow() + timeout);
        var id = job.Id.ToString();
        var reply = new TaskCompletionSource<QueryEmbeddingReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = reply;

        // One deadline for the whole round trip, a publish that hangs on a blocked broker included.
        using var timer = new CancellationTokenSource(timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        try
        {
            await EnsureReplyQueueAsync(linked.Token);
            await _publisher.PublishAsync(
                topology.WorkExchange, RabbitMqTopology.TaskRoutingKey, JsonSerializer.SerializeToUtf8Bytes(job, JsonSerializerOptions.Web),
                id, attempt: 1, reason: null, linked.Token, correlationId: id, replyTo: _replyQueue);
            var answer = await reply.Task.WaitAsync(linked.Token);
            if (answer is { Model: { } model, Vector: { } vector })
            {
                return new QueryEmbedding(model, vector);
            }
            logger.LogWarning("Query job {JobId} failed on the worker: {Error}", id, answer.Error);
            return null;
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("No reply to query job {JobId} within {Timeout}", id, timeout);
            return null;
        }
#pragma warning disable CA1031 // The broker being down must not fail the search: the caller answers without the vector.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Query job {JobId} could not be sent", id);
            return null;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_replyChannel is not null)
        {
            await _replyChannel.DisposeAsync();
        }
        await _publisher.DisposeAsync();
        _lock.Dispose();
    }

    public static QueryEmbeddingJob DeserializeJob(ReadOnlyMemory<byte> body) =>
        JsonSerializer.Deserialize<QueryEmbeddingJob>(body.Span, JsonSerializerOptions.Web)
            ?? throw new JsonException("Empty query job message.");

    /// <summary>An ask job (P18a): the same fields as a query job, plus the site.</summary>
    public static AskJob DeserializeAskJob(ReadOnlyMemory<byte> body) =>
        JsonSerializer.Deserialize<AskJob>(body.Span, JsonSerializerOptions.Web)
            ?? throw new JsonException("Empty ask job message.");

    /// <summary>Declares the reply queue and starts consuming it, once per channel (again after the connection was replaced).</summary>
    private async Task EnsureReplyQueueAsync(CancellationToken cancellationToken)
    {
        if (_replyChannel is { IsOpen: true })
        {
            return;
        }
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_replyChannel is { IsOpen: true })
            {
                return;
            }
            if (_replyChannel is not null)
            {
                await _replyChannel.DisposeAsync();
            }
            var amqp = await connection.GetAsync(cancellationToken);
            var channel = await amqp.CreateChannelAsync(cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(_replyQueue, durable: false, exclusive: true, autoDelete: true, cancellationToken: cancellationToken);
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += (_, delivery) =>
            {
                OnReply(delivery);
                return Task.CompletedTask;
            };
            await channel.BasicConsumeAsync(_replyQueue, autoAck: true, consumer, cancellationToken);
            _replyChannel = channel;
        }
        finally
        {
            _lock.Release();
        }
    }

    private void OnReply(BasicDeliverEventArgs delivery)
    {
        var id = delivery.BasicProperties.CorrelationId;
        if (id is null || !_pending.TryGetValue(id, out var waiting))
        {
            logger.LogInformation("Dropped a reply nobody waits for (correlation id {CorrelationId}): it came after the timeout", id);
            return;
        }
        try
        {
            var reply = JsonSerializer.Deserialize<QueryEmbeddingReply>(delivery.Body.Span, JsonSerializerOptions.Web)
                ?? throw new JsonException("Empty query reply.");
            waiting.TrySetResult(reply);
        }
        catch (JsonException exception)
        {
            waiting.TrySetResult(new QueryEmbeddingReply(null, null, $"Unreadable reply: {exception.Message}"));
        }
    }
}
