namespace Scraper.Application.Scaling;

/// <summary>
/// Limits for the worker autoscaler (P14, ADR 0018), from <c>Autoscaler__*</c> settings. Validated when built, so a bad
/// value stops the autoscaler at startup instead of producing odd scaling later.
/// </summary>
public sealed record AutoscalerOptions
{
    public static readonly AutoscalerOptions Default = new(minWorkers: 2, maxWorkers: 4, messagesPerWorker: 20, cooldownSeconds: 30, scaleInDelaySeconds: 60);

    public AutoscalerOptions(int minWorkers, int maxWorkers, int messagesPerWorker, int cooldownSeconds, int scaleInDelaySeconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minWorkers, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxWorkers, minWorkers);
        ArgumentOutOfRangeException.ThrowIfLessThan(messagesPerWorker, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(cooldownSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(scaleInDelaySeconds);
        MinWorkers = minWorkers;
        MaxWorkers = maxWorkers;
        MessagesPerWorker = messagesPerWorker;
        Cooldown = TimeSpan.FromSeconds(cooldownSeconds);
        ScaleInDelay = TimeSpan.FromSeconds(scaleInDelaySeconds);
    }

    public int MinWorkers { get; }

    public int MaxWorkers { get; }

    /// <summary>Ready messages one worker is expected to handle: wanted workers = ceil(queue / this), clamped to min..max.</summary>
    public int MessagesPerWorker { get; }

    /// <summary>No scaling change within this time of the previous one.</summary>
    public TimeSpan Cooldown { get; }

    /// <summary>A lower target must hold this long before workers are removed (hysteresis).</summary>
    public TimeSpan ScaleInDelay { get; }
}
