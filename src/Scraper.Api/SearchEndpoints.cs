using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Application.Search;
using Scraper.Contracts;
using Scraper.Domain.Content;

namespace Scraper.Api;

/// <summary>Full-text search and hybrid search over chunks (viewer).</summary>
public static class SearchEndpoints
{
    private const int DefaultTop = 10;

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
        app.MapGet("/search/hybrid", HybridAsync)
            .RequireAuthorization(Policies.Viewer)
            .WithTags("Search")
            .WithName("HybridSearch")
            .WithSummary("Hybrid search over the chunks of current documents, best first: the top 20 by keyword (any word of q) "
                + "and the top 20 by meaning (the question embedded on a worker), fused by reciprocal rank (k = 60). Each hit has "
                + "its URL, heading path, snippet, keyword rank, vector distance and fused score. If no worker embeds q within "
                + "the reply timeout, the hits are keyword only and degraded is true. chunker picks the chunks searched: Structure "
                + "(the default, the chunks /ask uses) or SentenceWindow (overlapping windows, for the evaluation's comparison).")
            .Produces<HybridSearchResponse>()
            .ProducesValidationProblem();
        return app;
    }

    private static async Task<IResult> HybridAsync(
        HybridSearchQueries queries, CancellationToken cancellationToken, string? q = null, string? site = null, int? top = null,
        string? chunker = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(q))
        {
            errors["q"] = ["Required: the question or words to search for."];
        }
        if (top is < 1 or > IChunkRetriever.PerList)
        {
            errors["top"] = [$"Must be between 1 and {IChunkRetriever.PerList}."];
        }
        // By name only: Enum.TryParse would also take "1" or "Structure,SentenceWindow".
        var name = chunker is null
            ? nameof(ChunkerKind.Structure)
            : Enum.GetNames<ChunkerKind>().SingleOrDefault(n => n.Equals(chunker, StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            errors["chunker"] = [$"Must be one of: {string.Join(", ", Enum.GetNames<ChunkerKind>())}."];
        }
        return errors.Count > 0
            ? Results.ValidationProblem(errors)
            : Results.Ok(await queries.SearchAsync(q!, site, top ?? DefaultTop, Enum.Parse<ChunkerKind>(name!), cancellationToken));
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
