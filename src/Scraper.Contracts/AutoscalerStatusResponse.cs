namespace Scraper.Contracts;

/// <summary>
/// Body of <c>GET /autoscaler</c> (P14). <see cref="State"/> is "running", or "stopped" when the autoscaler hasn't reported
/// for 30 s (then the worker count is fixed, and the numbers other than the decisions are null). <see cref="RecentDecisions"/>
/// are the last scaling changes, newest first; they stay visible after the autoscaler stops.
/// </summary>
public sealed record AutoscalerStatusResponse(
    string State,
    int? MinWorkers,
    int? MaxWorkers,
    int? MessagesPerWorker,
    int? CurrentWorkers,
    int? TargetWorkers,
    long? QueueLength,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<ScalingDecisionResponse> RecentDecisions);

/// <summary>One scaling change: when, from how many workers to how many, the ready messages at the time, and why.</summary>
public sealed record ScalingDecisionResponse(DateTimeOffset At, int From, int To, long QueueLength, string Reason);
