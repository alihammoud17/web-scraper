namespace Scraper.Application.Scaling;

/// <summary>The autoscaler's latest reading, refreshed on every poll.</summary>
public sealed record AutoscalerStatus(
    int MinWorkers, int MaxWorkers, int MessagesPerWorker, int CurrentWorkers, int TargetWorkers, long QueueLength, DateTimeOffset UpdatedAt);

/// <summary>One scaling change: when, from how many workers to how many, the queue length at the time, and why.</summary>
public sealed record ScalingEvent(DateTimeOffset At, int From, int To, long QueueLength, string Reason);

/// <summary>Written by the autoscaler on every poll (status) and on every change (decision).</summary>
public interface IAutoscalerLog
{
    Task WriteStatusAsync(AutoscalerStatus status, CancellationToken cancellationToken);

    Task RecordDecisionAsync(ScalingEvent decision, CancellationToken cancellationToken);
}

/// <summary>Read by the API: the status (null once it has expired, i.e. the autoscaler is stopped) and recent decisions.</summary>
public interface IAutoscalerStatusReader
{
    Task<AutoscalerStatus?> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>The most recent decisions, newest first.</summary>
    Task<IReadOnlyList<ScalingEvent>> GetRecentDecisionsAsync(int count, CancellationToken cancellationToken);
}

/// <summary>Ready messages in the work queue (not those in flight or waiting in a retry tier).</summary>
public interface IWorkQueueStats
{
    Task<long> GetQueueLengthAsync(CancellationToken cancellationToken);
}
