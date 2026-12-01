using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using Scraper.Api.Auth;
using Scraper.Contracts;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary><c>POST /auth/token</c> against a migrated database with the two seeded users.</summary>
public sealed class TokenEndpointTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    private ApiFactory? _factory;

    private HttpClient Client => (_factory ?? throw new InvalidOperationException("Not initialized.")).CreateClient();

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(database.ConnectionString))
        {
            return; // skipped: no SCRAPER_TEST_POSTGRES
        }
        _factory = new ApiFactory(database.ConnectionString);
        await using var context = database.CreateContext();
        await new UserSeeder(context, new PasswordHasher<User>())
            .SeedAsync(new SeedPasswords(ApiFactory.AdminPassword, ApiFactory.ViewerPassword), CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task The_admin_gets_a_valid_admin_token()
    {
        var response = await Client.PostAsJsonAsync("/auth/token", new TokenRequest("admin", ApiFactory.AdminPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(body);
        Assert.Equal("admin", body.Role);
        Assert.Equal("Bearer", body.TokenType);
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(
            body.AccessToken, JwtSettings.FromKey(ApiFactory.SigningKey).ValidationParameters());
        Assert.True(validation.IsValid);
        Assert.True(validation.ClaimsIdentity.HasClaim("role", "admin"));
    }

    [PostgresFact]
    public async Task The_viewer_gets_a_viewer_token()
    {
        var response = await Client.PostAsJsonAsync("/auth/token", new TokenRequest("viewer", ApiFactory.ViewerPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("viewer", (await response.Content.ReadFromJsonAsync<TokenResponse>())?.Role);
    }

    [PostgresFact]
    public async Task A_wrong_password_and_an_unknown_user_get_the_same_401()
    {
        var wrongPassword = await Client.PostAsJsonAsync("/auth/token", new TokenRequest("admin", ApiFactory.ViewerPassword));
        var unknownUser = await Client.PostAsJsonAsync("/auth/token", new TokenRequest("nobody", ApiFactory.AdminPassword));

        foreach (var response in new[] { wrongPassword, unknownUser })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
            Assert.Equal("Invalid username or password.", problem?.Detail);
        }
    }

    [PostgresFact]
    public async Task Usernames_are_case_sensitive()
    {
        var response = await Client.PostAsJsonAsync("/auth/token", new TokenRequest("Admin", ApiFactory.AdminPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_blank_username_or_password_is_a_validation_problem()
    {
        // Validation happens before the database is queried, so no Postgres is needed.
        await using var factory = new ApiFactory();
        var response = await factory.CreateClient().PostAsJsonAsync("/auth/token", new TokenRequest(" ", ""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Contains("username", problem.Errors.Keys);
        Assert.Contains("password", problem.Errors.Keys);
    }
}
