using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Contracts;

namespace Scraper.Api;

/// <summary>Documents and their version history (viewer).</summary>
public static class DocumentEndpoints
{
    public static IEndpointRouteBuilder MapDocuments(this IEndpointRouteBuilder app)
    {
        var documents = app.MapGroup("/documents").WithTags("Documents").RequireAuthorization(Policies.Viewer);
        documents.MapGet("", ListAsync)
            .WithName("ListDocuments")
            .WithSummary("Documents, most recently changed first. Filters: site, status (active or removed; both when omitted), "
                + "from (inclusive) and to (exclusive) on when the content last changed.")
            .Produces<PagedResponse<DocumentSummary>>()
            .ProducesValidationProblem();
        documents.MapGet("/{id:guid}", GetAsync)
            .WithName("GetDocument")
            .WithSummary("A document's current version: title, structured blocks, concepts, site fields and latest metrics.")
            .Produces<DocumentResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        documents.MapGet("/{id:guid}/versions", VersionsAsync)
            .WithName("GetDocumentVersions")
            .WithSummary("A document's versions, newest first (one per distinct content hash).")
            .Produces<IReadOnlyList<DocumentVersionSummary>>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        return app;
    }

    private static async Task<IResult> ListAsync(
        DocumentQueries queries, CancellationToken cancellationToken, string? site = null, string? status = null,
        DateTimeOffset? from = null, DateTimeOffset? to = null, int? page = null, int? pageSize = null)
    {
        var errors = new Dictionary<string, string[]>();
        var paging = PageRequest.From(page, pageSize, errors);
        var wanted = status?.Trim().ToLowerInvariant();
        if (wanted is not null and not DocumentQueries.Active and not DocumentQueries.Removed)
        {
            errors["status"] = ["Use \"active\" or \"removed\" (omit for both)."];
        }
        if (from is { } lower && to is { } upper && lower >= upper)
        {
            errors["to"] = ["Must be later than from."];
        }
        return errors.Count > 0
            ? Results.ValidationProblem(errors)
            : Results.Ok(await queries.ListAsync(site, wanted, from, to, paging, cancellationToken));
    }

    private static async Task<IResult> GetAsync(Guid id, DocumentQueries queries, CancellationToken cancellationToken) =>
        await queries.GetAsync(id, cancellationToken) is { } document
            ? Results.Ok(document)
            : Results.Problem($"No document {id}.", statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> VersionsAsync(Guid id, DocumentQueries queries, CancellationToken cancellationToken) =>
        await queries.VersionsAsync(id, cancellationToken) is { } versions
            ? Results.Ok(versions)
            : Results.Problem($"No document {id}.", statusCode: StatusCodes.Status404NotFound);
}
