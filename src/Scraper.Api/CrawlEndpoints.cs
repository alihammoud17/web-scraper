using Scraper.Api.Auth;
using Scraper.Application.Crawling;
using Scraper.Contracts;
using Scraper.Domain.Crawling;

namespace Scraper.Api;

/// <summary>Crawl control. Starting a crawl needs the admin role.</summary>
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
        return app;
    }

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
            StartCrawlResult.Started started => Results.Accepted(uri: null, new StartCrawlResponse(started.JobId, started.SeedCount)),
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
