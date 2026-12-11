using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Scraper.Application.Ai;
using Scraper.Infrastructure.Messaging;

namespace Scraper.Infrastructure.Tests;

/// <summary>
/// Query-time request-reply (P17) against a real broker: the client publishes a job with a correlation id and its reply
/// queue, and a fake worker on <c>query.tasks</c> answers (or doesn't). Timeout 1 s.
/// </summary>
public sealed class RabbitMqQueryClientTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private readonly TestRabbit _rabbit = new();
    private RabbitMqConnection? _connection;
    private RabbitMqQueryClient? _client;

    [RabbitFact]
    public async Task A_reply_with_the_correlation_id_returns_the_model_and_the_vector()
    {
        var jobs = new List<(QueryEmbeddingJob Job, IReadOnlyBasicProperties Properties)>();
        await StartWorkerAsync((job, properties) =>
        {
            jobs.Add((job, properties));
            return Task.FromResult<QueryEmbeddingReply?>(new QueryEmbeddingReply("nomic-embed-text", [1f, 2f], null));
        });

        var embedding = await Client().EmbedAsync("withCredentials", CancellationToken.None);

        Assert.NotNull(embedding);
        Assert.Equal("nomic-embed-text", embedding.Model);
        Assert.Equal([1f, 2f], embedding.Vector);
        var (job, properties) = Assert.Single(jobs);
        Assert.Equal("withCredentials", job.Text);
        Assert.Equal(job.Id.ToString(), properties.CorrelationId);
        Assert.StartsWith($"{_rabbit.Topology.WorkExchange}.reply.", properties.ReplyTo, StringComparison.Ordinal);
        Assert.InRange(job.Deadline - DateTimeOffset.UtcNow, TimeSpan.Zero, Timeout);
    }

    [RabbitFact]
    public async Task Without_a_worker_the_answer_is_null_after_the_timeout()
    {
        await DeclareAsync();
        var clock = Stopwatch.StartNew();

        var embedding = await Client().EmbedAsync("jenkins", CancellationToken.None);

        Assert.Null(embedding);
        Assert.InRange(clock.Elapsed, Timeout - TimeSpan.FromMilliseconds(50), Timeout * 4);
    }

    [RabbitFact]
    public async Task An_error_reply_returns_null_without_waiting_for_the_timeout()
    {
        await StartWorkerAsync((_, _) => Task.FromResult<QueryEmbeddingReply?>(new QueryEmbeddingReply(null, null, "HttpRequestException: refused")));
        var clock = Stopwatch.StartNew();

        var embedding = await Client().EmbedAsync("jenkins", CancellationToken.None);

        Assert.Null(embedding);
        Assert.True(clock.Elapsed < Timeout, $"took {clock.Elapsed}");
    }

    [RabbitFact]
    public async Task A_late_reply_is_dropped_and_the_next_request_gets_its_own()
    {
        var first = true;
        await StartWorkerAsync(async (job, _) =>
        {
            if (first)
            {
                first = false;
                await Task.Delay(Timeout * 1.5); // answers after the client stopped waiting
            }
            return new QueryEmbeddingReply("m", [job.Text.Length], null);
        });

        var late = await Client().EmbedAsync("first", CancellationToken.None);
        await Task.Delay(Timeout); // the late reply arrives and is dropped
        var next = await Client().EmbedAsync("second!", CancellationToken.None);

        Assert.Null(late);
        Assert.Equal([7f], next?.Vector ?? []);
    }

    [RabbitFact]
    public async Task Concurrent_requests_each_get_their_own_reply()
    {
        await StartWorkerAsync((job, _) => Task.FromResult<QueryEmbeddingReply?>(new QueryEmbeddingReply("m", [job.Text.Length], null)));
        var client = Client();

        var answers = await Task.WhenAll(client.EmbedAsync("a", CancellationToken.None), client.EmbedAsync("bbb", CancellationToken.None));

        Assert.Equal([1f], answers[0]?.Vector ?? []);
        Assert.Equal([3f], answers[1]?.Vector ?? []);
    }

    [RabbitFact]
    public async Task A_rejected_job_lands_in_the_query_dead_letter_queue()
    {
        await StartWorkerAsync((_, _) => Task.FromResult<QueryEmbeddingReply?>(null)); // null: the fake worker rejects it

        Assert.Null(await Client().EmbedAsync("jenkins", CancellationToken.None));

        await _rabbit.WaitForCountAsync(_rabbit.Topology.DeadLetterQueue, 1, TimeSpan.FromSeconds(10));
    }

    [RabbitFact]
    public async Task An_ask_job_has_the_ask_type_and_its_site_and_returns_the_worker_s_answer()
    {
        var answer = new AskAnswer(AskStatus.Grounded, "Use withCredentials [1].", [], "claude-haiku-5-5", "Every sentence cites one of the 6 excerpts sent ([1]).");
        (AskJob Job, string? Type)? seen = null;
        await StartRawWorkerAsync(delivery =>
        {
            seen = (RabbitMqQueryClient.DeserializeAskJob(delivery.Body), delivery.BasicProperties.Type);
            return Task.FromResult<object?>(new AskReply(answer, null));
        });

        var reply = await Client().AskAsync("withCredentials?", "jenkins-io", CancellationToken.None);

        Assert.Equal(AskStatus.Grounded, reply?.Answer?.Status);
        Assert.Equal(answer.Text, reply?.Answer?.Text);
        Assert.Equal(("withCredentials?", "jenkins-io", AskJob.MessageType), (seen?.Job.Text, seen?.Job.Site, seen?.Type));
    }

    [RabbitFact]
    public async Task An_ask_error_reply_comes_back_as_an_error_at_once()
    {
        await StartRawWorkerAsync(_ => Task.FromResult<object?>(new AskReply(null, "HttpRequestException: refused")));
        var clock = Stopwatch.StartNew();

        var reply = await Client().AskAsync("jenkins", null, CancellationToken.None);

        Assert.Equal((null, "HttpRequestException: refused"), (reply?.Answer, reply?.Error));
        Assert.True(clock.Elapsed < Timeout, $"took {clock.Elapsed}");
    }

    [RabbitFact]
    public async Task Without_a_worker_an_ask_is_null_after_the_timeout()
    {
        await DeclareAsync();

        Assert.Null(await Client().AskAsync("jenkins", null, CancellationToken.None));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync();
        }
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
        if (TestRabbit.Uri is not null)
        {
            await _rabbit.DisposeAsync();
        }
    }

    private RabbitMqQueryClient Client()
    {
        _connection ??= new RabbitMqConnection(TestRabbit.Factory());
        return _client ??= new RabbitMqQueryClient(
            _connection, _rabbit.Topology, Options.Create(new ModelJobOptions { ReplyTimeoutSeconds = (int)Timeout.TotalSeconds }),
            TimeProvider.System, NullLogger<RabbitMqQueryClient>.Instance);
    }

    private async Task DeclareAsync()
    {
        await using var channel = await (await _rabbit.ConnectAsync()).CreateChannelAsync();
        await _rabbit.Topology.DeclareCoreAsync(channel, CancellationToken.None);
    }

    /// <summary>
    /// A fake worker on <c>query.tasks</c>: replies to the reply-to queue with the request's correlation id, or rejects the
    /// job when <paramref name="answer"/> returns null.
    /// </summary>
    private Task StartWorkerAsync(Func<QueryEmbeddingJob, IReadOnlyBasicProperties, Task<QueryEmbeddingReply?>> answer) =>
        StartRawWorkerAsync(async delivery => await answer(RabbitMqQueryClient.DeserializeJob(delivery.Body), delivery.BasicProperties));

    /// <summary>The fake worker for any job: <paramref name="answer"/> sees the delivery and returns the reply (null: reject).</summary>
    private async Task StartRawWorkerAsync(Func<BasicDeliverEventArgs, Task<object?>> answer)
    {
        var channel = await (await _rabbit.ConnectAsync()).CreateChannelAsync();
        await _rabbit.Topology.DeclareCoreAsync(channel, CancellationToken.None);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var reply = await answer(delivery);
            if (reply is null)
            {
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
                return;
            }
            var properties = new BasicProperties { CorrelationId = delivery.BasicProperties.CorrelationId };
            await channel.BasicPublishAsync(
                string.Empty, delivery.BasicProperties.ReplyTo!, mandatory: false, properties,
                JsonSerializer.SerializeToUtf8Bytes(reply, reply.GetType(), JsonSerializerOptions.Web));
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        };
        await channel.BasicConsumeAsync(_rabbit.Topology.WorkQueue, autoAck: false, consumer);
    }
}
