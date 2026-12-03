using Scraper.Api.Auth;
using Scraper.Application.Scaling;
using Scraper.Contracts;

namespace Scraper.Api;

/// <summary>
/// The worker autoscaler's status and recent decisions (viewer, P14). Read from Redis, where the autoscaler writes them:
/// the API never talks to the autoscaler or to Docker.
/// </summary>
public static class AutoscalerEndpoints
{
    public const int RecentDecisionCount = 10;

    public static IEndpointRouteBuilder MapAutoscaler(this IEndpointRouteBuilder app)
    {
        app.MapGet("/autoscaler", GetStatus)
            .RequireAuthorization(Policies.Viewer)
            .WithTags("Autoscaler")
            .WithName("GetAutoscaler")
            .WithSummary("The worker autoscaler: running or stopped, its limits, current and target workers, and the last 10 decisions.")
            .Produces<AutoscalerStatusResponse>();
        return app;
    }

    private static async Task<IResult> GetStatus(IAutoscalerStatusReader reader, CancellationToken cancellationToken)
    {
        var status = await reader.GetStatusAsync(cancellationToken);
        var decisions = (await reader.GetRecentDecisionsAsync(RecentDecisionCount, cancellationToken))
            .Select(d => new ScalingDecisionResponse(d.At, d.From, d.To, d.QueueLength, d.Reason))
            .ToList();
        return Results.Ok(status is null
            ? new AutoscalerStatusResponse("stopped", null, null, null, null, null, null, null, decisions)
            : new AutoscalerStatusResponse("running", status.MinWorkers, status.MaxWorkers, status.MessagesPerWorker,
                status.CurrentWorkers, status.TargetWorkers, status.QueueLength, status.UpdatedAt, decisions));
    }
}
