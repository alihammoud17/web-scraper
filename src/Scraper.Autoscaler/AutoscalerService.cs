using Scraper.Application.Scaling;

namespace Scraper.Autoscaler;

/// <summary>
/// Every 5 s: reads the work queue's ready messages and the running workers, asks <see cref="AutoscalePolicy"/> for a
/// target and, when it differs, scales the workers (P14, ADR 0018). Each change is one Information log line and one entry
/// in Redis; readings that hold the count log at Debug only. The status in Redis is refreshed on every poll, so the
/// dashboard shows the autoscaler as stopped within 30 s of it stopping.
/// </summary>
public sealed class AutoscalerService(
    AutoscalerOptions options,
    IWorkQueueStats queue,
    IWorkerScaler scaler,
    IAutoscalerLog log,
    TimeProvider time,
    ILogger<AutoscalerService> logger) : BackgroundService
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    private AutoscaleState _state = AutoscaleState.Initial;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Autoscaler started: workers {Min}..{Max}, {PerWorker} ready messages per worker, cooldown {Cooldown} s, scale-in delay {Delay} s",
            options.MinWorkers, options.MaxWorkers, options.MessagesPerWorker, options.Cooldown.TotalSeconds, options.ScaleInDelay.TotalSeconds);

        using var timer = new PeriodicTimer(PollInterval, time);
        do
        {
            try
            {
                await PollOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // One failed reading (broker restarting, docker busy) must not stop the autoscaler; the next poll retries.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                logger.LogWarning(ex, "Autoscaler poll failed; retrying in {Interval} s", PollInterval.TotalSeconds);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>One reading and, if needed, one scaling change. The state only advances once a change has been applied.</summary>
    internal async Task<ScalingDecision> PollOnceAsync(CancellationToken cancellationToken)
    {
        var ready = await queue.GetQueueLengthAsync(cancellationToken);
        var current = await scaler.CountWorkersAsync(cancellationToken);
        var now = time.GetUtcNow();
        var decision = AutoscalePolicy.Decide(options, _state, ready, current, now);

        if (decision.Changes)
        {
            logger.LogInformation("Scaling worker {From} → {To}: {Reason}", decision.Current, decision.Target, decision.Reason);
            await scaler.ScaleAsync(decision.Target, cancellationToken);
            await log.RecordDecisionAsync(new ScalingEvent(now, decision.Current, decision.Target, ready, decision.Reason), cancellationToken);
        }
        else
        {
            logger.LogDebug("Holding worker at {Workers}: {Reason}", current, decision.Reason);
        }
        _state = decision.State;

        await log.WriteStatusAsync(new AutoscalerStatus(
            options.MinWorkers, options.MaxWorkers, options.MessagesPerWorker, current, decision.Target, ready, now), cancellationToken);
        return decision;
    }
}
