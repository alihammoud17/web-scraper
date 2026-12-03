using Scraper.Application.Scaling;

namespace Scraper.Autoscaler;

/// <summary>
/// Every 5 s: reads the work queue's ready messages and the running workers, asks <see cref="AutoscalePolicy"/> for a
/// target and, when it differs, scales the workers (P14, ADR 0018). Each applied change is one Information log line and one
/// entry in Redis; readings that hold the count log at Debug only. The status in Redis is refreshed on every poll (before a
/// scale command, and again when a poll fails), so the dashboard shows the autoscaler as stopped only within 30 s of the
/// process stopping.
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
    private AutoscalerStatus? _lastStatus;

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
                await PollSafelyAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// One poll that never throws (except on shutdown). When a reading or the scale command fails, the last status is
    /// written again, so the dashboard only says "stopped" once the process has really stopped; the next poll retries.
    /// </summary>
    internal async Task PollSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await PollOnceAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // One failed reading (broker restarting, docker busy) must not stop the autoscaler; the next poll retries.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex, "Autoscaler poll failed; retrying in {Interval} s", PollInterval.TotalSeconds);
            if (_lastStatus is not null)
            {
                await TryWriteStatusAsync(_lastStatus, cancellationToken);
            }
        }
    }

    /// <summary>
    /// One reading and, if needed, one scaling change. The status is written before the scale command, which can wait up
    /// to the workers' drain time. A change counts (state, cooldown, log line, decision) only once the command succeeded;
    /// recording the decision in Redis is best-effort.
    /// </summary>
    internal async Task<ScalingDecision> PollOnceAsync(CancellationToken cancellationToken)
    {
        var ready = await queue.GetQueueLengthAsync(cancellationToken);
        var current = await scaler.CountWorkersAsync(cancellationToken);
        var now = time.GetUtcNow();
        var decision = AutoscalePolicy.Decide(options, _state, ready, current, now);

        _lastStatus = new AutoscalerStatus(
            options.MinWorkers, options.MaxWorkers, options.MessagesPerWorker, current, decision.Target, ready, now);
        await TryWriteStatusAsync(_lastStatus, cancellationToken);

        if (!decision.Changes)
        {
            logger.LogDebug("Holding worker at {Workers}: {Reason}", current, decision.Reason);
            _state = decision.State;
            return decision;
        }

        await scaler.ScaleAsync(decision.Target, cancellationToken); // throws on failure: state unchanged, retried next poll
        _state = decision.State;
        logger.LogInformation("Scaling worker {From} → {To}: {Reason}", decision.Current, decision.Target, decision.Reason);
        try
        {
            await log.RecordDecisionAsync(new ScalingEvent(now, decision.Current, decision.Target, ready, decision.Reason), cancellationToken);
        }
#pragma warning disable CA1031 // The change is applied; a Redis error only loses its entry on the dashboard (the log line has it).
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex, "Could not record the scaling decision in Redis");
        }
        return decision;
    }

    private async Task TryWriteStatusAsync(AutoscalerStatus status, CancellationToken cancellationToken)
    {
        try
        {
            await log.WriteStatusAsync(status, cancellationToken);
        }
#pragma warning disable CA1031 // The status is informational; Redis being down must not block scaling.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex, "Could not write the autoscaler status to Redis");
        }
    }
}
