using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Scraper.Api.Auth;
using Scraper.Domain.Users;

namespace Scraper.Api.Tests;

/// <summary>The published OpenAPI document: the brief's exact paths, and the Bearer scheme Scalar authorizes with.</summary>
public class OpenApiTests
{
    // The brief's paths plus /auth/token, GET /crawls and POST /crawls/{id}/cancel (plan decisions 17-19), as OpenAPI writes them.
    private static readonly string[] ExpectedOperations =
    [
        "GET /health",
        "POST /auth/token",
        "POST /crawls",
        "GET /crawls",
        "GET /crawls/{id}",
        "POST /crawls/{id}/cancel",
        "GET /pages/{id}/raw",
        "GET /documents",
        "GET /documents/{id}",
        "GET /documents/{id}/versions",
        "GET /documents/{id}/versions/{number}",
        "GET /documents/{id}/metrics",
        "GET /search",
        "GET /search/hybrid",
        "POST /ask",
        "GET /sites",
        "GET /dlq",
        "POST /dlq/{id}/retry",
        "GET /autoscaler",
    ];

    private static readonly string[] PublicOperations = ["GET /health", "POST /auth/token"];

    [Fact]
    public async Task The_document_lists_exactly_the_api_operations()
    {
        using var document = await DocumentAsync();

        Assert.Equal(ExpectedOperations.Order(StringComparer.Ordinal), Operations(document).Select(o => o.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_document_defines_the_bearer_scheme()
    {
        using var document = await DocumentAsync();

        var scheme = document.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", scheme.GetProperty("type").GetString());
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        Assert.Equal("JWT", scheme.GetProperty("bearerFormat").GetString());
    }

    [Fact]
    public async Task Protected_operations_require_the_bearer_scheme_and_public_ones_do_not()
    {
        using var document = await DocumentAsync();

        foreach (var (key, operation) in Operations(document))
        {
            var secured = operation.TryGetProperty("security", out var security)
                && security.EnumerateArray().Any(r => r.TryGetProperty("Bearer", out _));
            Assert.True(secured != PublicOperations.Contains(key), $"{key}: secured = {secured}.");
            if (secured)
            {
                Assert.True(operation.GetProperty("responses").TryGetProperty("401", out _), $"{key} documents no 401.");
            }
        }
    }

    [Fact]
    public async Task Every_success_with_a_body_declares_its_schema()
    {
        // The web UI's types are generated from this document: a 200 without a schema becomes "no body" (never) there.
        using var document = await DocumentAsync();

        var missing = Operations(document)
            .Where(o => o.Operation.GetProperty("responses").TryGetProperty("200", out var ok) && !ok.TryGetProperty("content", out _))
            .Select(o => o.Key)
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public async Task The_old_retry_path_is_gone()
    {
        await using var factory = new ApiFactory();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/dead-letters/{Guid.CreateVersion7()}/retry");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", AuthMatrixTests.Token(UserRole.Admin, JwtSettings.FromKey(ApiFactory.SigningKey), TimeProvider.System));

        var response = await factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<JsonDocument> DocumentAsync()
    {
        await using var factory = new ApiFactory();
        var response = await factory.CreateClient().GetAsync("/openapi/v1.json"); // no token: the docs are public
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static IEnumerable<(string Key, JsonElement Operation)> Operations(JsonDocument document) =>
        document.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Where(op => op.Name is "get" or "post" or "put" or "delete" or "patch")
                .Select(op => ($"{op.Name.ToUpperInvariant()} {path.Name}", op.Value)));
}
