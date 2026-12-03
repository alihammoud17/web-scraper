using Scraper.Application.Scaling;

namespace Scraper.Application.Tests;

public class AutoscalePolicyTests
{
    // min 2, max 4, 20 messages per worker, 30 s cooldown, 60 s scale-in delay
    private static readonly AutoscalerOptions Options = AutoscalerOptions.Default;
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 2)]
    [InlineData(40, 2)]
    [InlineData(41, 3)]
    [InlineData(60, 3)]
    [InlineData(61, 4)]
    [InlineData(10_000, 4)]
    public void Wanted_is_queue_over_messages_per_worker_clamped(long ready, int expected)
    {
        Assert.Equal(expected, AutoscalePolicy.Wanted(Options, ready));
    }

    [Fact]
    public void Scales_out_on_a_single_reading()
    {
        var decision = AutoscalePolicy.Decide(Options, AutoscaleState.Initial, readyMessages: 137, currentWorkers: 2, T0);

        Assert.True(decision.Changes);
        Assert.Equal(4, decision.Target);
        Assert.Equal("queue 137 ready, 20 per worker", decision.Reason);
        Assert.Equal(T0, decision.State.LastChangeAt);
    }

    [Fact]
    public void Scale_out_is_clamped_to_max()
    {
        var decision = AutoscalePolicy.Decide(Options, AutoscaleState.Initial, readyMessages: 5_000, currentWorkers: 3, T0);

        Assert.Equal(4, decision.Target);
    }

    [Fact]
    public void Holds_when_the_wanted_count_is_running()
    {
        var decision = AutoscalePolicy.Decide(Options, AutoscaleState.Initial, readyMessages: 50, currentWorkers: 3, T0);

        Assert.False(decision.Changes);
        Assert.Null(decision.State.LowerTargetSince);
    }

    [Fact]
    public void Does_not_scale_in_before_the_delay()
    {
        var first = AutoscalePolicy.Decide(Options, AutoscaleState.Initial, readyMessages: 0, currentWorkers: 4, T0);
        var later = AutoscalePolicy.Decide(Options, first.State, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(59));

        Assert.False(first.Changes);
        Assert.False(later.Changes);
        Assert.Equal(T0, later.State.LowerTargetSince);
        Assert.StartsWith("scale-in delay (59/60 s)", later.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Scales_in_after_the_delay_to_the_highest_count_wanted_in_the_window()
    {
        var state = AutoscaleState.Initial;
        state = AutoscalePolicy.Decide(Options, state, readyMessages: 0, currentWorkers: 4, T0).State;              // wants 2
        state = AutoscalePolicy.Decide(Options, state, readyMessages: 55, currentWorkers: 4, T0.AddSeconds(20)).State; // wants 3
        state = AutoscalePolicy.Decide(Options, state, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(40)).State;  // wants 2

        var decision = AutoscalePolicy.Decide(Options, state, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(60));

        Assert.True(decision.Changes);
        Assert.Equal(3, decision.Target);
        Assert.Null(decision.State.LowerTargetSince);
    }

    [Fact]
    public void A_reading_that_wants_the_current_count_closes_the_window()
    {
        var state = AutoscalePolicy.Decide(Options, AutoscaleState.Initial, readyMessages: 0, currentWorkers: 4, T0).State;
        state = AutoscalePolicy.Decide(Options, state, readyMessages: 100, currentWorkers: 4, T0.AddSeconds(30)).State; // wants 4
        var decision = AutoscalePolicy.Decide(Options, state, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(61));

        Assert.False(decision.Changes); // the window restarted at 61 s
        Assert.Equal(T0.AddSeconds(61), decision.State.LowerTargetSince);
    }

    [Fact]
    public void Cooldown_blocks_scale_out()
    {
        var state = new AutoscaleState(LastChangeAt: T0, LowerTargetSince: null, HighestTargetInWindow: 0, WindowWorkers: 0);

        var during = AutoscalePolicy.Decide(Options, state, readyMessages: 137, currentWorkers: 3, T0.AddSeconds(29));
        var after = AutoscalePolicy.Decide(Options, state, readyMessages: 137, currentWorkers: 3, T0.AddSeconds(30));

        Assert.False(during.Changes);
        Assert.StartsWith("cooldown", during.Reason, StringComparison.Ordinal);
        Assert.Equal(4, after.Target);
    }

    [Fact]
    public void Cooldown_blocks_scale_in_after_the_delay()
    {
        var options = new AutoscalerOptions(2, 4, 20, cooldownSeconds: 120, scaleInDelaySeconds: 60);
        var state = new AutoscaleState(LastChangeAt: T0, LowerTargetSince: T0, HighestTargetInWindow: 2, WindowWorkers: 4);

        var during = AutoscalePolicy.Decide(options, state, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(90));
        var after = AutoscalePolicy.Decide(options, during.State, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(120));

        Assert.False(during.Changes);
        Assert.Equal(2, after.Target);
    }

    [Fact]
    public void Below_min_scales_up_at_once_even_in_cooldown()
    {
        var state = new AutoscaleState(LastChangeAt: T0, LowerTargetSince: null, HighestTargetInWindow: 0, WindowWorkers: 0);

        var decision = AutoscalePolicy.Decide(Options, state, readyMessages: 0, currentWorkers: 1, T0.AddSeconds(1));

        Assert.Equal(2, decision.Target);
        Assert.Equal("below the minimum of 2", decision.Reason);
    }

    [Fact]
    public void Above_max_scales_down_at_once()
    {
        var options = new AutoscalerOptions(2, 2, 20, 30, 60);

        var decision = AutoscalePolicy.Decide(options, AutoscaleState.Initial, readyMessages: 500, currentWorkers: 4, T0);

        Assert.Equal(2, decision.Target);
        Assert.Equal("above the maximum of 2", decision.Reason);
    }

    [Fact]
    public void An_empty_queue_ends_at_min()
    {
        var state = AutoscalePolicy.Decide(Options, AutoscaleState.Initial, readyMessages: 0, currentWorkers: 4, T0).State;

        var decision = AutoscalePolicy.Decide(Options, state, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(60));

        Assert.Equal(2, decision.Target);
    }

    [Fact]
    public void A_worker_count_changed_outside_the_autoscaler_restarts_the_window()
    {
        var options = new AutoscalerOptions(1, 4, 20, 30, 60);
        var state = AutoscalePolicy.Decide(options, AutoscaleState.Initial, readyMessages: 55, currentWorkers: 4, T0).State; // wants 3
        // A worker crashes: 3 run now, and the queue wants 1.
        var after = AutoscalePolicy.Decide(options, state, readyMessages: 0, currentWorkers: 3, T0.AddSeconds(30));
        var delayOver = AutoscalePolicy.Decide(options, after.State, readyMessages: 0, currentWorkers: 3, T0.AddSeconds(60));

        Assert.False(after.Changes);
        Assert.Equal((T0.AddSeconds(30), 1, 3), (after.State.LowerTargetSince, after.State.HighestTargetInWindow, after.State.WindowWorkers));
        Assert.False(delayOver.Changes); // 30 s at 3 workers, not 60: the old readings don't count
        Assert.Null(delayOver.State.LastChangeAt); // a hold never starts a cooldown
    }

    [Fact]
    public void A_window_at_another_count_never_turns_scale_in_into_scale_out()
    {
        var options = new AutoscalerOptions(1, 4, 20, 30, 60);
        var stale = new AutoscaleState(LastChangeAt: null, LowerTargetSince: T0, HighestTargetInWindow: 3, WindowWorkers: 4);

        var decision = AutoscalePolicy.Decide(options, stale, readyMessages: 0, currentWorkers: 2, T0.AddSeconds(120));

        Assert.False(decision.Changes);
        Assert.Equal(2, decision.State.WindowWorkers);
    }

    [Fact]
    public void A_scale_in_target_equal_to_the_current_count_is_a_hold_that_keeps_the_cooldown_clock()
    {
        var corrupt = new AutoscaleState(LastChangeAt: null, LowerTargetSince: T0, HighestTargetInWindow: 4, WindowWorkers: 4);

        var decision = AutoscalePolicy.Decide(Options, corrupt, readyMessages: 0, currentWorkers: 4, T0.AddSeconds(60));

        Assert.False(decision.Changes);
        Assert.Null(decision.State.LastChangeAt);
    }

    [Theory]
    [InlineData(0, 4, 20, 30, 60)]  // min < 1
    [InlineData(3, 2, 20, 30, 60)]  // max < min
    [InlineData(2, 4, 0, 30, 60)]   // messages per worker < 1
    [InlineData(2, 4, 20, -1, 60)]  // negative cooldown
    [InlineData(2, 4, 20, 30, -1)]  // negative delay
    public void Invalid_options_are_rejected(int min, int max, int perWorker, int cooldown, int delay)
    {
        Assert.ThrowsAny<ArgumentException>(() => new AutoscalerOptions(min, max, perWorker, cooldown, delay));
    }
}
