using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Scraper.Api.Tests;

/// <summary>Every mapped endpoint has a row in <see cref="EndpointMatrix"/>, so none escapes the auth matrix.</summary>
public class EndpointCoverageTests
{
    [Fact]
    public void Every_mapped_endpoint_is_in_the_matrix_and_nothing_else()
    {
        using var factory = new ApiFactory();
        _ = factory.Server; // starts the host, which maps the endpoints

        var mapped = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } route && !IsDocs(route))
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"]).Select(m => $"{m} {Route(e)}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(EndpointMatrix.All.Select(e => e.Key).Order(StringComparer.Ordinal), mapped);
    }

    // A group's own route ("/crawls" + "") is reported as "/crawls/"; routing matches it without the slash.
    private static string Route(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText is { Length: > 1 } raw ? raw.TrimEnd('/') : endpoint.RoutePattern.RawText ?? string.Empty;

    // The OpenAPI document and Scalar's pages are documentation, deliberately anonymous (plan decision 13).
    private static bool IsDocs(string route) =>
        route.StartsWith("/openapi", StringComparison.Ordinal) || route.StartsWith("/scalar", StringComparison.Ordinal);
}
