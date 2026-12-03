namespace Scraper.Application.Scaling;

/// <summary>What the policy remembers between readings: the last change and the current scale-in window.</summary>
/// <param name="LastChangeAt">When the worker count last changed (null: not since the autoscaler started).</param>
/// <param name="LowerTargetSince">Since when every reading wanted fewer workers than are running (null: no window open).</param>
/// <param name="HighestTargetInWindow">The highest wanted count seen in that window; scale-in goes to this one.</param>
/// <param name="WindowWorkers">The worker count the window was opened at. If the count changes outside the autoscaler (a
/// crash, a manual stop), the window's readings no longer apply and it starts again.</param>
public sealed record AutoscaleState(DateTimeOffset? LastChangeAt, DateTimeOffset? LowerTargetSince, int HighestTargetInWindow, int WindowWorkers)
{
    public static readonly AutoscaleState Initial = new(null, null, 0, 0);
}

/// <summary>The outcome of one reading: the worker count to run, why, and the state for the next reading.</summary>
public sealed record ScalingDecision(int Current, int Target, string Reason, AutoscaleState State)
{
    public bool Changes => Target != Current;
}

/// <summary>
/// Decides the worker count from the work queue length (P14, ADR 0018). A pure function, so every rule is unit-tested:
/// <list type="bullet">
/// <item>wanted = clamp(ceil(ready / messages per worker), min, max);</item>
/// <item>outside min..max (a crashed worker, a changed limit): back inside at once;</item>
/// <item>scale out to the wanted count on a single reading;</item>
/// <item>scale in only after a lower count has been wanted for the whole scale-in delay, and then to the highest count
/// wanted in that window (hysteresis: a queue that dips between bursts doesn't remove workers);</item>
/// <item>no change within the cooldown of the last one.</item>
/// </list>
/// </summary>
public static class AutoscalePolicy
{
    public static int Wanted(AutoscalerOptions options, long readyMessages)
    {
        ArgumentNullException.ThrowIfNull(options);
        var perWorker = (readyMessages + options.MessagesPerWorker - 1) / options.MessagesPerWorker;
        return (int)Math.Clamp(perWorker, options.MinWorkers, options.MaxWorkers);
    }

    public static ScalingDecision Decide(AutoscalerOptions options, AutoscaleState state, long readyMessages, int currentWorkers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(state);
        var wanted = Wanted(options, readyMessages);
        var load = $"queue {readyMessages} ready, {options.MessagesPerWorker} per worker";

        if (currentWorkers < options.MinWorkers)
        {
            return Change(options.MinWorkers, $"below the minimum of {options.MinWorkers}");
        }
        if (currentWorkers > options.MaxWorkers)
        {
            return Change(options.MaxWorkers, $"above the maximum of {options.MaxWorkers}");
        }

        var inCooldown = state.LastChangeAt is { } last && now - last < options.Cooldown;
        if (wanted > currentWorkers)
        {
            var closed = state with { LowerTargetSince = null, HighestTargetInWindow = 0, WindowWorkers = 0 };
            return inCooldown ? Hold(closed, $"cooldown; {load}") : Change(wanted, load);
        }
        if (wanted == currentWorkers)
        {
            return Hold(state with { LowerTargetSince = null, HighestTargetInWindow = 0, WindowWorkers = 0 }, load);
        }

        // Fewer workers wanted: open or extend the scale-in window. A window opened at another worker count starts again.
        var window = state.LowerTargetSince is null || state.WindowWorkers != currentWorkers
            ? state with { LowerTargetSince = now, HighestTargetInWindow = wanted, WindowWorkers = currentWorkers }
            : state with { HighestTargetInWindow = Math.Max(state.HighestTargetInWindow, wanted) };
        var held = now - window.LowerTargetSince!.Value;
        if (held < options.ScaleInDelay)
        {
            return Hold(window, $"scale-in delay ({(int)held.TotalSeconds}/{(int)options.ScaleInDelay.TotalSeconds} s); {load}");
        }
        if (inCooldown)
        {
            return Hold(window, $"cooldown; {load}");
        }
        if (window.HighestTargetInWindow >= currentWorkers)
        {
            // Can't happen while the window only holds readings at this count; a scale-in never keeps or adds workers.
            return Hold(window with { LowerTargetSince = null, HighestTargetInWindow = 0, WindowWorkers = 0 }, load);
        }
        return Change(window.HighestTargetInWindow, $"{load}, lower for {(int)held.TotalSeconds} s");

        ScalingDecision Change(int target, string reason) =>
            new(currentWorkers, target, reason, new AutoscaleState(now, null, 0, 0));

        ScalingDecision Hold(AutoscaleState next, string reason) =>
            new(currentWorkers, currentWorkers, reason, next);
    }
}
