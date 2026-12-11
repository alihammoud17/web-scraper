namespace Scraper.Api.Tests;

/// <summary>Who may call an endpoint.</summary>
public enum Access
{
    Public,
    Viewer,
    Admin,
}

/// <summary>
/// One mapped endpoint: its route template exactly as mapped (what <see cref="EndpointCoverageTests"/> compares), a
/// concrete path to call, the access it requires, and a request body (when it takes one) that the handler rejects or
/// handles without side effects.
/// </summary>
public sealed record EndpointCase(string Method, string Route, string Path, Access Access, string? Body = null)
{
    public string Key => $"{Method} {Route}";
}

/// <summary>
/// Every endpoint of the API and the role it requires. A new endpoint must get a row here, or the coverage guard fails;
/// the auth matrix then checks it with every kind of caller.
/// </summary>
public static class EndpointMatrix
{
    private static readonly string AnyId = Guid.CreateVersion7().ToString();

    public static readonly IReadOnlyList<EndpointCase> All =
    [
        new("GET", "/health", "/health", Access.Public),
        // A blank username is rejected before the database is queried: proves the handler ran without a token.
        new("POST", "/auth/token", "/auth/token", Access.Public, """{"username":"","password":""}"""),
        // A blank siteId is a validation problem: no job is created.
        new("POST", "/crawls", "/crawls", Access.Admin, """{"siteId":""}"""),
        new("GET", "/crawls", "/crawls", Access.Viewer),
        new("GET", "/crawls/{id:guid}", $"/crawls/{AnyId}", Access.Viewer),
        // An unknown id: 404, nothing is cancelled.
        new("POST", "/crawls/{id:guid}/cancel", $"/crawls/{AnyId}/cancel", Access.Admin),
        new("GET", "/pages/{id:guid}/raw", $"/pages/{AnyId}/raw", Access.Viewer),
        new("GET", "/documents", "/documents", Access.Viewer),
        new("GET", "/documents/{id:guid}", $"/documents/{AnyId}", Access.Viewer),
        new("GET", "/documents/{id:guid}/versions", $"/documents/{AnyId}/versions", Access.Viewer),
        new("GET", "/documents/{id:guid}/versions/{number:int}", $"/documents/{AnyId}/versions/1", Access.Viewer),
        new("GET", "/documents/{id:guid}/metrics", $"/documents/{AnyId}/metrics", Access.Viewer),
        new("GET", "/search", "/search?q=pipeline", Access.Viewer),
        new("GET", "/search/hybrid", "/search/hybrid?q=pipeline", Access.Viewer),
        // A blank question is a validation problem: no job is published, no database is needed.
        new("POST", "/ask", "/ask", Access.Viewer, """{"question":""}"""),
        new("GET", "/sites", "/sites", Access.Viewer),
        new("GET", "/dlq", "/dlq", Access.Admin),
        new("POST", "/dlq/{id:guid}/retry", $"/dlq/{AnyId}/retry", Access.Admin),
        new("GET", "/autoscaler", "/autoscaler", Access.Viewer),
    ];

    public static EndpointCase Find(string key) => All.Single(e => e.Key == key);

    public static TheoryData<string> Protected() => Keys(e => e.Access != Access.Public);

    public static TheoryData<string> Public() => Keys(e => e.Access == Access.Public);

    public static TheoryData<string> AdminOnly() => Keys(e => e.Access == Access.Admin);

    public static TheoryData<string> ViewerOrAdmin() => Keys(e => e.Access == Access.Viewer);

    private static TheoryData<string> Keys(Func<EndpointCase, bool> predicate)
    {
        var data = new TheoryData<string>();
        foreach (var endpoint in All.Where(predicate))
        {
            data.Add(endpoint.Key);
        }
        return data;
    }
}
