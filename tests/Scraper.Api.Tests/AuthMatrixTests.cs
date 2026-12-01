using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Scraper.Api.Auth;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>
/// The auth × role matrix: every endpoint with every kind of caller. Denied calls never reach a handler (authorization
/// runs first), so they need no database. Allowed calls reach the handler; they run against a real database, and
/// "allowed" means the answer is neither 401 nor 403 (what the handler then answers is tested per endpoint).
/// </summary>
public sealed class AuthMatrixTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly JwtSettings Settings = JwtSettings.FromKey(ApiFactory.SigningKey);

    private static readonly string ViewerToken = Token(UserRole.Viewer, Settings, TimeProvider.System);
    private static readonly string AdminToken = Token(UserRole.Admin, Settings, TimeProvider.System);
    private static readonly string WrongKeyToken = Token(
        UserRole.Admin, JwtSettings.FromKey("another-signing-key-with-at-least-32-characters"), TimeProvider.System);
    private static readonly string ExpiredToken = Token(UserRole.Admin, Settings, new FixedTime(DateTimeOffset.UtcNow.AddHours(-2)));

    [Theory]
    [MemberData(nameof(EndpointMatrix.Protected), MemberType = typeof(EndpointMatrix))]
    public async Task Without_a_token_a_protected_endpoint_answers_401_problem(string key)
    {
        await using var factory = new ApiFactory();
        var response = await SendAsync(factory, EndpointMatrix.Find(key), token: null);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Contains(response.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
    }

    [Theory]
    [MemberData(nameof(EndpointMatrix.Protected), MemberType = typeof(EndpointMatrix))]
    public async Task A_token_signed_with_another_key_answers_401(string key)
    {
        await using var factory = new ApiFactory();
        await AssertProblemAsync(await SendAsync(factory, EndpointMatrix.Find(key), WrongKeyToken), HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(EndpointMatrix.Protected), MemberType = typeof(EndpointMatrix))]
    public async Task An_expired_token_answers_401(string key)
    {
        await using var factory = new ApiFactory();
        await AssertProblemAsync(await SendAsync(factory, EndpointMatrix.Find(key), ExpiredToken), HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(EndpointMatrix.AdminOnly), MemberType = typeof(EndpointMatrix))]
    public async Task A_viewer_on_an_admin_endpoint_answers_403_problem(string key)
    {
        await using var factory = new ApiFactory();
        await AssertProblemAsync(await SendAsync(factory, EndpointMatrix.Find(key), ViewerToken), HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(EndpointMatrix.Public), MemberType = typeof(EndpointMatrix))]
    public async Task A_public_endpoint_answers_without_a_token(string key)
    {
        await using var factory = new ApiFactory();
        var response = await SendAsync(factory, EndpointMatrix.Find(key), token: null);
        AssertReachedHandler(response);
    }

    [PostgresTheory]
    [MemberData(nameof(EndpointMatrix.AdminOnly), MemberType = typeof(EndpointMatrix))]
    public async Task An_admin_may_call_an_admin_endpoint(string key)
    {
        await using var factory = new ApiFactory(database.ConnectionString);
        AssertReachedHandler(await SendAsync(factory, EndpointMatrix.Find(key), AdminToken));
    }

    [PostgresTheory]
    [MemberData(nameof(EndpointMatrix.ViewerOrAdmin), MemberType = typeof(EndpointMatrix))]
    public async Task A_viewer_and_an_admin_may_call_a_viewer_endpoint(string key)
    {
        await using var factory = new ApiFactory(database.ConnectionString);
        AssertReachedHandler(await SendAsync(factory, EndpointMatrix.Find(key), ViewerToken));
        AssertReachedHandler(await SendAsync(factory, EndpointMatrix.Find(key), AdminToken));
    }

    internal static string Token(UserRole role, JwtSettings settings, TimeProvider time) =>
        new TokenService(settings, time).Issue(User.Create(role == UserRole.Admin ? "admin" : "viewer", "hash", role)).AccessToken;

    internal static async Task<HttpResponseMessage> SendAsync(ApiFactory factory, EndpointCase endpoint, string? token)
    {
        using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), endpoint.Path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        if (endpoint.Body is not null)
        {
            request.Content = new StringContent(endpoint.Body, Encoding.UTF8, "application/json");
        }
        return await factory.CreateClient().SendAsync(request);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"\"status\":{(int)expected}", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static void AssertReachedHandler(HttpResponseMessage response)
    {
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        // A handled answer, not a crash; /health is 503 here because Redis and RabbitMQ point nowhere.
        Assert.True((int)response.StatusCode < 500 || response.StatusCode == HttpStatusCode.ServiceUnavailable, $"Got {(int)response.StatusCode}.");
    }
}
