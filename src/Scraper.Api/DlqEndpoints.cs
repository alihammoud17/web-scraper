using Scraper.Api.Auth;
using Scraper.Application.Crawling;

namespace Scraper.Api;

/// <summary>The dead-letter queue: tasks that failed permanently or ran out of retries (admin only).</summary>
public static class DlqEndpoints
{
    public static IEndpointRouteBuilder MapDlq(this IEndpointRouteBuilder app)
    {
        var dlq = app.MapGroup("/dlq").WithTags("Dead-letter queue").RequireAuthorization(Policies.Admin);
        dlq.MapPost("/{id:guid}/retry", RetryAsync)
            .WithName("RetryDeadLetter")
            .WithSummary("Re-queue a dead-lettered task from attempt 1 and reopen its crawl (admin). The id is the dead-letter entry's.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }

    private static async Task<IResult> RetryAsync(Guid id, RetryDeadLetter useCase, CancellationToken cancellationToken) =>
        await useCase.ExecuteAsync(id, cancellationToken) switch
        {
            RetryDeadLetterResult.Requeued => Results.Accepted(),
            RetryDeadLetterResult.NotFound => Results.Problem($"No dead-letter entry {id}.", statusCode: StatusCodes.Status404NotFound),
            RetryDeadLetterResult.NotDeadLettered notDead => Results.Problem(
                $"The task of dead-letter entry {id} is {notDead.Status}, not dead-lettered (already retried?).", statusCode: StatusCodes.Status409Conflict),
            RetryDeadLetterResult.JobCancelled cancelled => Results.Problem(
                $"Crawl {cancelled.JobId} was cancelled; start a new crawl instead of retrying its tasks.", statusCode: StatusCodes.Status409Conflict),
            _ => Results.Problem(statusCode: StatusCodes.Status500InternalServerError),
        };
}
