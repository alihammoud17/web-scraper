using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Application.Crawling;
using Scraper.Contracts;

namespace Scraper.Api;

/// <summary>
/// The dead-letter queue: crawl tasks and index jobs that failed permanently or ran out of retries, and query jobs that
/// failed (admin only).
/// </summary>
public static class DlqEndpoints
{
    public static IEndpointRouteBuilder MapDlq(this IEndpointRouteBuilder app)
    {
        var dlq = app.MapGroup("/dlq").WithTags("Dead-letter queue").RequireAuthorization(Policies.Admin);
        dlq.MapGet("", ListAsync)
            .WithName("ListDeadLetters")
            .WithSummary("Dead-lettered crawl tasks, index jobs and query jobs not retried yet, newest first: kind, URL or question, "
                + "last error, attempt count (admin).")
            .Produces<PagedResponse<DeadLetterResponse>>()
            .ProducesValidationProblem();
        dlq.MapPost("/{id:guid}/retry", RetryAsync)
            .WithName("RetryDeadLetter")
            .WithSummary("Re-queue a dead letter from attempt 1 (admin): a crawl task reopens its crawl, an index job goes back on the index queue. "
                + "A query job can't be retried (409): search again. The id is the dead-letter entry's.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }

    private static async Task<IResult> ListAsync(DlqQueries queries, CancellationToken cancellationToken, int? page = null, int? pageSize = null)
    {
        var errors = new Dictionary<string, string[]>();
        var paging = PageRequest.From(page, pageSize, errors);
        return errors.Count > 0 ? Results.ValidationProblem(errors) : Results.Ok(await queries.ListAsync(paging, cancellationToken));
    }

    private static async Task<IResult> RetryAsync(Guid id, RetryDeadLetter useCase, CancellationToken cancellationToken) =>
        await useCase.ExecuteAsync(id, cancellationToken) switch
        {
            RetryDeadLetterResult.Requeued or RetryDeadLetterResult.RequeuedIndex => Results.Accepted(),
            RetryDeadLetterResult.AlreadyRetried => Results.Problem(
                $"The index job of dead-letter entry {id} was already retried.", statusCode: StatusCodes.Status409Conflict),
            RetryDeadLetterResult.NotRetryable => Results.Problem(
                $"Dead-letter entry {id} is a query job: nobody waits for its answer any more. Search again instead.",
                statusCode: StatusCodes.Status409Conflict),
            RetryDeadLetterResult.NotFound => Results.Problem($"No dead-letter entry {id}.", statusCode: StatusCodes.Status404NotFound),
            RetryDeadLetterResult.NotDeadLettered notDead => Results.Problem(
                $"The task of dead-letter entry {id} is {notDead.Status}, not dead-lettered (already retried?).", statusCode: StatusCodes.Status409Conflict),
            RetryDeadLetterResult.JobCancelled cancelled => Results.Problem(
                $"Crawl {cancelled.JobId} was cancelled; start a new crawl instead of retrying its tasks.", statusCode: StatusCodes.Status409Conflict),
            _ => Results.Problem(statusCode: StatusCodes.Status500InternalServerError),
        };
}
