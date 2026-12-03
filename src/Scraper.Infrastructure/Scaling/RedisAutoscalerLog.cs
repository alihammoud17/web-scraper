using System.Text.Json;
using Scraper.Application.Scaling;
using StackExchange.Redis;

namespace Scraper.Infrastructure.Scaling;

/// <summary>
/// The autoscaler's status and recent decisions in Redis (P14, ADR 0018), so the API can show them without talking to the
/// autoscaler. <c>autoscaler:status</c> is one JSON value refreshed on every poll with a 30 s TTL: when it has expired, the
/// autoscaler is stopped. <c>autoscaler:decisions</c> is a list of the last 20 changes, newest first. The full history is
/// in the autoscaler's log.
/// </summary>
public sealed class RedisAutoscalerLog(IConnectionMultiplexer redis, string prefix = "autoscaler", TimeSpan? statusTtl = null)
    : IAutoscalerLog, IAutoscalerStatusReader
{
    public const int KeptDecisions = 20;
    public static readonly TimeSpan DefaultStatusTtl = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly TimeSpan _statusTtl = statusTtl ?? DefaultStatusTtl;

    private string StatusKey => $"{prefix}:status";

    private string DecisionsKey => $"{prefix}:decisions";

    public Task WriteStatusAsync(AutoscalerStatus status, CancellationToken cancellationToken) =>
        redis.GetDatabase().StringSetAsync(StatusKey, JsonSerializer.Serialize(status, Json), _statusTtl);

    public async Task RecordDecisionAsync(ScalingEvent decision, CancellationToken cancellationToken)
    {
        var db = redis.GetDatabase();
        var transaction = db.CreateTransaction();
        _ = transaction.ListLeftPushAsync(DecisionsKey, JsonSerializer.Serialize(decision, Json));
        _ = transaction.ListTrimAsync(DecisionsKey, 0, KeptDecisions - 1);
        await transaction.ExecuteAsync();
    }

    public async Task<AutoscalerStatus?> GetStatusAsync(CancellationToken cancellationToken)
    {
        var value = await redis.GetDatabase().StringGetAsync(StatusKey);
        return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<AutoscalerStatus>(value.ToString(), Json);
    }

    public async Task<IReadOnlyList<ScalingEvent>> GetRecentDecisionsAsync(int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var values = await redis.GetDatabase().ListRangeAsync(DecisionsKey, 0, count - 1);
        return [.. values.Select(v => JsonSerializer.Deserialize<ScalingEvent>(v.ToString(), Json)!)];
    }
}
