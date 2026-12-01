using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Application.Crawling;
using Scraper.Contracts;
using Scraper.Domain.Crawling;

namespace Scraper.Api;

/// <summary>
/// Crawls: start (admin), list and follow (viewer), cancel (admin). Crawls are shared: every admin manages every crawl,
/// and viewers see all of them (plan decision 18).
/// </summary>
public static class CrawlEndpoints
{
    public static IEndpointRouteBuilder MapCrawls(this IEndpointRouteBuilder app)
    {
        var crawls = app.MapGroup("/crawls").WithTags("Crawls");
        crawls.MapPost("", StartCrawlAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("StartCrawl")
            .WithSummary("Start a full or incremental crawl of a site (admin).")
            .Produces<StartCrawlResponse>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        crawls.MapGet("", ListAsync)
            .RequireAuthorization(Policies.Viewer)
            .WithName("ListCrawls")
            .WithSummary("Crawls, newest first, with task counts per status. Filters: site, status (Pending, Running, Completed, Failed, Cancelled).")
            .Produces<PagedResponse<CrawlSummary>>()
            .ProducesValidationProblem();
        crawls.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(Policies.Viewer)
            .WithName(GetCrawlRoute)
            .WithSummary("A crawl's progress: task counts by status, plus the failing and dead-lettered tasks with their errors.")
            .Produces<CrawlProgressResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        crawls.MapPost("/{id:guid}/cancel", CancelAsync)
            .RequireAuthorization(Policies.Admin)
            .WithName("CancelCrawl")
            .WithSummary("Stop a pending or running crawl (admin): its remaining tasks are skipped without a request; nothing is deleted.")
            .Produces<CancelCrawlResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }

    private const string GetCrawlRoute = "GetCrawl";

    private static async Task<IResult> ListAsync(
        CrawlQueries queries, CancellationToken cancellationToken, string? site = null, string? status = null, int? page = null, int? pageSize = null)
    {
        var errors = new Dictionary<string, string[]>();
        var paging = PageRequest.From(page, pageSize, errors);
        CrawlJobStatus? wanted = null;
        if (status is not null)
        {
            if (EnumNames.TryParse<CrawlJobStatus>(status, out var parsed))
            {
                wanted = parsed;
            }
            else
            {
                errors["status"] = [$"Use one of: {string.Join(", ", Enum.GetNames<CrawlJobStatus>())}."];
            }
        }
        return errors.Count > 0
            ? Results.ValidationProblem(errors)
            : Results.Ok(await queries.ListAsync(site, wanted, paging, cancellationToken));
    }

    private static async Task<IResult> GetAsync(Guid id, CrawlQueries queries, CancellationToken cancellationToken) =>
        await queries.GetAsync(id, cancellationToken) is { } progress
            ? Results.Ok(progress)
            : Results.Problem($"No crawl {id}.", statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> CancelAsync(Guid id, CancelCrawl useCase, CancellationToken cancellationToken) =>
        await useCase.ExecuteAsync(id, cancellationToken) switch
        {
            CancelCrawlResult.Cancelled => Results.Accepted($"/crawls/{id}", new CancelCrawlResponse(id, nameof(CrawlJobStatus.Cancelled))),
            CancelCrawlResult.NotFound => Results.Problem($"No crawl {id}.", statusCode: StatusCodes.Status404NotFound),
            CancelCrawlResult.AlreadyFinished finished => Results.Problem(
                $"Crawl {id} is already {finished.Status}.", statusCode: StatusCodes.Status409Conflict),
            _ => Results.Problem(statusCode: StatusCodes.Status500InternalServerError),
        };

    private static async Task<IResult> StartCrawlAsync(StartCrawlRequest request, StartCrawl useCase, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SiteId))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["siteId"] = ["Required."] });
        }
        var mode = CrawlMode.Full;
        if (request.Mode is not null && !Enum.TryParse(request.Mode, ignoreCase: true, out mode))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["mode"] = ["Use \"Full\" or \"Incremental\"."] });
        }

        var result = await useCase.ExecuteAsync(new StartCrawlCommand(request.SiteId, mode, request.Seeds), cancellationToken);
        return result switch
        {
            StartCrawlResult.Started started => Results.AcceptedAtRoute(
                GetCrawlRoute, new { id = started.JobId }, new StartCrawlResponse(started.JobId, started.SeedCount)),
            StartCrawlResult.SiteNotFound => Results.Problem($"No site '{request.SiteId}'.", statusCode: StatusCodes.Status404NotFound),
            StartCrawlResult.InvalidSeeds invalid => Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["seeds"] = [.. invalid.Seeds.Select(s => $"'{s}' is not a URL inside site '{request.SiteId}'.")],
            }),
            StartCrawlResult.QueueUnavailable unavailable => Results.Problem(
                $"The job {unavailable.JobId} was stored but its seeds couldn't be queued; it is marked failed.", statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.Problem(statusCode: StatusCodes.Status500InternalServerError),
        };
    }
}
