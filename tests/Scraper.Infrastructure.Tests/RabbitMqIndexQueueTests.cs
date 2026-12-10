using Scraper.Application.Ai;
using Scraper.Infrastructure.Messaging;

namespace Scraper.Infrastructure.Tests;

/// <summary>The index topology (P16b): the same declaration code as crawl tasks, on its own queues.</summary>
public sealed class RabbitMqIndexQueueTests : IAsyncLifetime
{
    private static readonly TimeSpan OneSecondTier = TimeSpan.FromSeconds(1);

    private readonly TestRabbit _crawl = new();
    private readonly TestRabbit _index = new();
    private RabbitMqConnection? _connection;

    [RabbitFact]
    public async Task An_index_job_is_confirmed_persistent_and_lands_in_its_own_work_queue()
    {
        await DeclareAsync();
        var message = new IndexJobMessage(Guid.CreateVersion7(), 1);

        await Queue().PublishAsync([message], CancellationToken.None);

        Assert.Equal(0u, await _crawl.CountAsync(_crawl.Topology.WorkQueue));
        await using var channel = await (await _index.ConnectAsync()).CreateChannelAsync();
        var delivery = await channel.BasicGetAsync(_index.Topology.WorkQueue, autoAck: true);
        Assert.NotNull(delivery);
        Assert.Equal(message, RabbitMqIndexQueue.Deserialize(delivery.Body));
        Assert.True(delivery.BasicProperties.Persistent);
        Assert.Equal($"index:{message.DocumentVersionId}:1", delivery.BasicProperties.MessageId);
    }

    [RabbitFact]
    public async Task A_retry_returns_to_the_index_queue_as_the_next_attempt()
    {
        await DeclareAsync();

        await Queue().PublishRetryAsync(new IndexJobMessage(Guid.CreateVersion7(), 1), OneSecondTier, "ollama down", CancellationToken.None);

        await _index.WaitForCountAsync(_index.Topology.WorkQueue, 1, TimeSpan.FromSeconds(10));
        await using var channel = await (await _index.ConnectAsync()).CreateChannelAsync();
        var delivery = await channel.BasicGetAsync(_index.Topology.WorkQueue, autoAck: true);
        Assert.Equal(2, RabbitMqIndexQueue.Deserialize(delivery!.Body).Attempt);
        Assert.Equal(0u, await _crawl.CountAsync(_crawl.Topology.WorkQueue));
    }

    [RabbitFact]
    public async Task A_dead_letter_reaches_the_index_dead_queue_not_the_crawl_one()
    {
        await DeclareAsync();

        await Queue().PublishDeadLetterAsync(new IndexJobMessage(Guid.CreateVersion7(), 5), "gave up after 5 attempts", CancellationToken.None);

        Assert.Equal(1u, await _index.CountAsync(_index.Topology.DeadLetterQueue));
        Assert.Equal(0u, await _crawl.CountAsync(_crawl.Topology.DeadLetterQueue));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
        if (TestRabbit.Uri is not null)
        {
            await _index.DisposeAsync();
            await _crawl.DisposeAsync();
        }
    }

    private RabbitMqIndexQueue Queue()
    {
        _connection ??= new RabbitMqConnection(TestRabbit.Factory());
        return new RabbitMqIndexQueue(_connection, _index.Topology);
    }

    /// <summary>Both topologies side by side, as a worker declares them.</summary>
    private async Task DeclareAsync()
    {
        await using var channel = await (await _index.ConnectAsync()).CreateChannelAsync();
        foreach (var topology in new[] { _crawl.Topology, _index.Topology })
        {
            await topology.DeclareCoreAsync(channel, CancellationToken.None);
            await topology.DeclareRetryTiersAsync(channel, [OneSecondTier], CancellationToken.None);
        }
    }
}
