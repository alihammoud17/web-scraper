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
/// The API's side of query-time request-reply (P17, ADR 0020). Each request is a job on <c>query.tasks</c> (confirmed)
/// whose correlation id is the job's id and whose reply-to is this instance's reply queue: <c>query.reply.&lt;guid&gt;</c>,
/// exclusive and auto-delete (it goes when this API instance goes), consumed with auto-ack. The reply completes the
/// waiting request; a reply nobody waits for any more (it came after the timeout) is dropped. Two kinds of job:
/// <see cref="QueryEmbeddingJob"/> (<c>/search/hybrid</c>: whatever goes wrong, the answer is null and the search carries
/// on without the vector) and <see cref="AskJob"/> (P18a, AMQP type <c>ask</c>: null only when no reply came in time, an
/// error reply otherwise).
/// </summary>
public sealed class RabbitMqQueryClient(
    RabbitMqConnection connection,
    [FromKeyedServices(RabbitMqTopology.QueryKey)] RabbitMqTopology topology,
    IOptions<ModelJobOptions> options,
    TimeProvider time,
    ILogger<RabbitMqQueryClient> logger) : IQueryEmbedder, IAnswerClient, IAsyncDisposable
{
    private readonly RabbitMqPublisher _publisher = new(connection, topology);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<byte[]>> _pending = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _replyQueue = $"{topology.WorkExchange}.reply.{Guid.NewGuid():N}";
    private IChannel? _replyChannel;

    private TimeSpan Timeout => TimeSpan.FromSeconds(options.Value.ReplyTimeoutSeconds);

    public async Task<QueryEmbedding?> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var job = new QueryEmbeddingJob(Guid.CreateVersion7(), text, time.GetUtcNow() + Timeout);
        try
        {
            var body = await RequestAsync(job.Id, JsonSerializer.SerializeToUtf8Bytes(job, JsonSerializerOptions.Web), type: null, cancellationToken);
            if (body is null)
            {
                return null;
            }
            var answer = Read(body, error => new QueryEmbeddingReply(null, null, error));
            if (answer is { Model: { } model, Vector: { } vector })
            {
                return new QueryEmbedding(model, vector);
            }
            logger.LogWarning("Query job {JobId} failed on the worker: {Error}", job.Id, answer.Error);
            return null;
        }
#pragma warning disable CA1031 // The broker being down must not fail the search: the caller answers without the vector.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Query job {JobId} could not be sent", job.Id);
            return null;
        }
    }

    public async Task<AskReply?> AskAsync(string question, string? site, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        var job = new AskJob(Guid.CreateVersion7(), question, site, time.GetUtcNow() + Timeout);
        try
        {
            var body = await RequestAsync(job.Id, JsonSerializer.SerializeToUtf8Bytes(job, JsonSerializerOptions.Web), AskJob.MessageType, cancellationToken);
            if (body is null)
            {
                return null;
            }
            var reply = Read(body, error => new AskReply(null, error));
            if (reply.Answer is null)
            {
                logger.LogWarning("Ask job {JobId} failed on the worker: {Error}", job.Id, reply.Error);
            }
            return reply;
        }
#pragma warning disable CA1031 // The broker being down is an error reply (502), not an exception (500).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            logger.LogWarning(exception, "Ask job {JobId} could not be sent", job.Id);
            return new AskReply(null, $"The ask job could not be sent: {exception.GetType().Name}");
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

    /// <summary>
    /// Publishes a job and waits for the body of its reply: null when none came within the timeout, which covers the whole
    /// round trip (a publish that hangs on a blocked broker included). Throws when the job can't be sent.
    /// </summary>
    private async Task<byte[]?> RequestAsync(Guid jobId, byte[] body, string? type, CancellationToken cancellationToken)
    {
        var id = jobId.ToString();
        var reply = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = reply;
        using var timer = new CancellationTokenSource(Timeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        try
        {
            await EnsureReplyQueueAsync(linked.Token);
            await _publisher.PublishAsync(
                topology.WorkExchange, RabbitMqTopology.TaskRoutingKey, body, id, attempt: 1, reason: null, linked.Token,
                correlationId: id, replyTo: _replyQueue, type: type);
            return await reply.Task.WaitAsync(linked.Token);
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("No reply to query job {JobId} within {Timeout}", id, Timeout);
            return null;
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private static T Read<T>(byte[] body, Func<string, T> unreadable)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, JsonSerializerOptions.Web) ?? unreadable("Empty reply.");
        }
        catch (JsonException exception)
        {
            return unreadable($"Unreadable reply: {exception.Message}");
        }
    }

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
        waiting.TrySetResult(delivery.Body.ToArray()); // the body's memory is only valid during this call
    }
}
