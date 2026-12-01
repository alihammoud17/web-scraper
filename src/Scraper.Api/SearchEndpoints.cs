using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Contracts;

namespace Scraper.Api;

/// <summary>Full-text search (viewer).</summary>
public static class SearchEndpoints
{
    public static IEndpointRouteBuilder MapSearch(this IEndpointRouteBuilder app)
    {
        app.MapGet("/search", SearchAsync)
            .RequireAuthorization(Policies.Viewer)
            .WithTags("Search")
            .WithName("Search")
            .WithSummary("Full-text search, best match first, with highlighted snippets. q uses web search syntax: "
                + "\"exact phrase\", or, -exclude. Titles weigh more than headings, headings more than body text and code.")
            .Produces<PagedResponse<SearchHit>>()
            .ProducesValidationProblem();
        return app;
    }

    private static async Task<IResult> SearchAsync(
        SearchQueries queries, CancellationToken cancellationToken, string? q = null, string? site = null, int? page = null, int? pageSize = null)
    {
        var errors = new Dictionary<string, string[]>();
        var paging = PageRequest.From(page, pageSize, errors);
        if (string.IsNullOrWhiteSpace(q))
        {
            errors["q"] = ["Required: the words to search for."];
        }
        return errors.Count > 0
            ? Results.ValidationProblem(errors)
            : Results.Ok(await queries.SearchAsync(q!, site, paging, cancellationToken));
    }
}
