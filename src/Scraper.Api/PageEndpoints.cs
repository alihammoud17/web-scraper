using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Contracts;

namespace Scraper.Api;

/// <summary>Raw pages: what a fetch actually received (viewer).</summary>
public static class PageEndpoints
{
    public static IEndpointRouteBuilder MapPages(this IEndpointRouteBuilder app)
    {
        app.MapGet("/pages/{id:guid}/raw", GetRawAsync)
            .RequireAuthorization(Policies.Viewer)
            .WithTags("Pages")
            .WithName("GetRawPage")
            .WithSummary("A page's latest fetch: status, headers, validators, fetch mode and the raw HTML (as a JSON string).")
            .Produces<PageRawResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        return app;
    }

    private static async Task<IResult> GetRawAsync(Guid id, PageQueries queries, CancellationToken cancellationToken) =>
        await queries.GetRawAsync(id, cancellationToken) switch
        {
            PageQueries.RawResult.Found found => Results.Ok(found.Page),
            PageQueries.RawResult.NeverFetched => Results.Problem($"Page {id} has no recorded fetch.", statusCode: StatusCodes.Status404NotFound),
            _ => Results.Problem($"No page {id}.", statusCode: StatusCodes.Status404NotFound),
        };
}
