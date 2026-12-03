using Scraper.Application.Scaling;
using Scraper.Infrastructure.Scaling;
using StackExchange.Redis;

namespace Scraper.Infrastructure.Tests;

public sealed class RedisAutoscalerLogTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private readonly ConnectionMultiplexer? _redis = string.IsNullOrWhiteSpace(TestRedis.ConnectionString) ? null : TestRedis.Connect();
    private readonly string _prefix = $"test-autoscaler-{Guid.NewGuid():N}";

    [RedisFact]
    public async Task Status_round_trips()
    {
        var log = new RedisAutoscalerLog(_redis!, _prefix);
        var status = new AutoscalerStatus(2, 4, 20, 2, 4, 137, T0);

        await log.WriteStatusAsync(status, CancellationToken.None);

        Assert.Equal(status, await log.GetStatusAsync(CancellationToken.None));
    }

    [RedisFact]
    public async Task No_status_means_stopped()
    {
        Assert.Null(await new RedisAutoscalerLog(_redis!, _prefix).GetStatusAsync(CancellationToken.None));
    }

    [RedisFact]
    public async Task Status_expires()
    {
        var log = new RedisAutoscalerLog(_redis!, _prefix, statusTtl: TimeSpan.FromMilliseconds(300));
        await log.WriteStatusAsync(new AutoscalerStatus(2, 4, 20, 2, 2, 0, T0), CancellationToken.None);

        await Task.Delay(600);

        Assert.Null(await log.GetStatusAsync(CancellationToken.None));
    }

    [RedisFact]
    public async Task Decisions_are_newest_first_and_trimmed_to_20()
    {
        var log = new RedisAutoscalerLog(_redis!, _prefix);
        for (var i = 0; i < 25; i++)
        {
            await log.RecordDecisionAsync(new ScalingEvent(T0.AddSeconds(i), 2, 4, i, $"reading {i}"), CancellationToken.None);
        }

        var recent = await log.GetRecentDecisionsAsync(10, CancellationToken.None);

        Assert.Equal(10, recent.Count);
        Assert.Equal("reading 24", recent[0].Reason);
        Assert.Equal(RedisAutoscalerLog.KeptDecisions, await _redis!.GetDatabase().ListLengthAsync($"{_prefix}:decisions"));
    }

    public void Dispose()
    {
        if (_redis is not null)
        {
            _redis.GetDatabase().KeyDelete([$"{_prefix}:status", $"{_prefix}:decisions"]);
            _redis.Dispose();
        }
    }
}
