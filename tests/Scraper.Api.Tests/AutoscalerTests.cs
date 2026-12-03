using System.Net.Http.Json;
using Scraper.Application.Scaling;
using Scraper.Contracts;
using Scraper.Domain.Users;

namespace Scraper.Api.Tests;

/// <summary><c>GET /autoscaler</c> over a fake status reader (no Redis).</summary>
public sealed class AutoscalerTests : IAsyncDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private readonly ApiFactory _factory = new();

    [Fact]
    public async Task A_running_autoscaler_shows_its_limits_workers_and_decisions()
    {
        _factory.Autoscaler.Status = new AutoscalerStatus(2, 4, 20, 2, 4, 137, T0);
        _factory.Autoscaler.Decisions.Add(new ScalingEvent(T0, 2, 4, 137, "queue 137 ready, 20 per worker"));

        var body = await _factory.ClientAs(UserRole.Viewer).GetFromJsonAsync<AutoscalerStatusResponse>("/autoscaler");

        Assert.NotNull(body);
        Assert.Equal(("running", 2, 4, 20, 2, 4, 137L, T0), (body.State, body.MinWorkers, body.MaxWorkers, body.MessagesPerWorker,
            body.CurrentWorkers, body.TargetWorkers, body.QueueLength, body.UpdatedAt));
        Assert.Equal(new ScalingDecisionResponse(T0, 2, 4, 137, "queue 137 ready, 20 per worker"), Assert.Single(body.RecentDecisions));
    }

    [Fact]
    public async Task A_stopped_autoscaler_still_shows_its_last_decisions()
    {
        _factory.Autoscaler.Decisions.Add(new ScalingEvent(T0, 4, 2, 0, "queue 0 ready, 20 per worker, lower for 60 s"));

        var body = await _factory.ClientAs(UserRole.Viewer).GetFromJsonAsync<AutoscalerStatusResponse>("/autoscaler");

        Assert.NotNull(body);
        Assert.Equal("stopped", body.State);
        Assert.Null(body.CurrentWorkers);
        Assert.Single(body.RecentDecisions);
    }

    [Fact]
    public async Task At_most_10_decisions_are_returned()
    {
        for (var i = 0; i < 15; i++)
        {
            _factory.Autoscaler.Decisions.Add(new ScalingEvent(T0.AddSeconds(-i), 2, 3, 50, $"reading {i}"));
        }

        var body = await _factory.ClientAs(UserRole.Viewer).GetFromJsonAsync<AutoscalerStatusResponse>("/autoscaler");

        Assert.Equal(AutoscalerEndpoints.RecentDecisionCount, body!.RecentDecisions.Count);
        Assert.Equal("reading 0", body.RecentDecisions[0].Reason);
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();
}
