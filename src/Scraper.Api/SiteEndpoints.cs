using Scraper.Api.Auth;
using Scraper.Api.Queries;
using Scraper.Contracts;

namespace Scraper.Api;

/// <summary>The configured crawl targets (viewer): the web UI's site filter and start-crawl form read them.</summary>
public static class SiteEndpoints
{
    public static IEndpointRouteBuilder MapSites(this IEndpointRouteBuilder app)
    {
        app.MapGet("/sites", async (SiteQueries queries, CancellationToken cancellationToken) => Results.Ok(await queries.ListAsync(cancellationToken)))
            .RequireAuthorization(Policies.Viewer)
            .WithTags("Sites")
            .WithName("ListSites")
            .WithSummary("The configured sites: id, name, base URL, fetch mode, rate, depth and page budget.")
            .Produces<IReadOnlyList<SiteSummary>>();
        return app;
    }
}
