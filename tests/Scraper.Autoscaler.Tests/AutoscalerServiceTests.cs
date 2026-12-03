using Microsoft.Extensions.Logging;
using Scraper.Application.Scaling;

namespace Scraper.Autoscaler.Tests;

public class AutoscalerServiceTests
{
    private readonly FakeQueue _queue = new();
    private readonly FakeScaler _scaler = new() { Workers = 2 };
    private readonly FakeLog _log = new();
    private readonly FakeTime _time = new();
    private readonly ListLogger _logger = new();

    private AutoscalerService Service() => new(AutoscalerOptions.Default, _queue, _scaler, _log, _time, _logger);

    [Fact]
    public async Task A_change_is_applied_logged_and_recorded()
    {
        _queue.Ready = 137;

        await Service().PollOnceAsync(CancellationToken.None);

        Assert.Equal([4], _scaler.ScaledTo);
        var decision = Assert.Single(_log.Decisions);
        Assert.Equal(new ScalingEvent(_time.Now, 2, 4, 137, "queue 137 ready, 20 per worker"), decision);
        Assert.Contains("Scaling worker 2 → 4: queue 137 ready, 20 per worker", _logger.InformationLines);
        var status = Assert.Single(_log.Statuses);
        Assert.Equal(new AutoscalerStatus(2, 4, 20, 2, 4, 137, _time.Now), status);
    }

    [Fact]
    public async Task Holding_scales_nothing_and_records_no_decision_but_refreshes_the_status()
    {
        _queue.Ready = 10;

        await Service().PollOnceAsync(CancellationToken.None);

        Assert.Empty(_scaler.ScaledTo);
        Assert.Empty(_log.Decisions);
        Assert.DoesNotContain(_logger.InformationLines, line => line.StartsWith("Scaling", StringComparison.Ordinal));
        Assert.Single(_log.Statuses);
    }

    [Fact]
    public async Task The_scale_in_window_carries_over_between_polls()
    {
        _scaler.Workers = 4;
        var service = Service();

        await service.PollOnceAsync(CancellationToken.None);
        _time.Now = _time.Now.AddSeconds(60);
        var decision = await service.PollOnceAsync(CancellationToken.None);

        Assert.Equal(2, decision.Target);
        Assert.Equal([2], _scaler.ScaledTo);
    }

    [Fact]
    public async Task A_failed_scale_records_nothing_and_is_tried_again()
    {
        _queue.Ready = 137;
        _scaler.Fail = true;
        var service = Service();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PollOnceAsync(CancellationToken.None));
        _scaler.Fail = false;
        _time.Now = _time.Now.AddSeconds(5); // within the cooldown, but the failed change didn't start one
        await service.PollOnceAsync(CancellationToken.None);

        Assert.Equal(_time.Now, Assert.Single(_log.Decisions).At);
        Assert.Equal([4], _scaler.ScaledTo);
    }

    private sealed class FakeQueue : IWorkQueueStats
    {
        public long Ready { get; set; }

        public Task<long> GetQueueLengthAsync(CancellationToken cancellationToken) => Task.FromResult(Ready);
    }

    private sealed class FakeScaler : IWorkerScaler
    {
        public int Workers { get; set; }

        public bool Fail { get; set; }

        public List<int> ScaledTo { get; } = [];

        public Task<int> CountWorkersAsync(CancellationToken cancellationToken) => Task.FromResult(Workers);

        public Task ScaleAsync(int workers, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("docker failed");
            }
            ScaledTo.Add(workers);
            Workers = workers;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeLog : IAutoscalerLog
    {
        public List<AutoscalerStatus> Statuses { get; } = [];

        public List<ScalingEvent> Decisions { get; } = [];

        public Task WriteStatusAsync(AutoscalerStatus status, CancellationToken cancellationToken)
        {
            Statuses.Add(status);
            return Task.CompletedTask;
        }

        public Task RecordDecisionAsync(ScalingEvent decision, CancellationToken cancellationToken)
        {
            Decisions.Add(decision);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ListLogger : ILogger<AutoscalerService>
    {
        public List<string> InformationLines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Information)
            {
                InformationLines.Add(formatter(state, exception));
            }
        }
    }
}
