using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary>
/// The real API host in memory. Settings come from <c>UseSetting</c>, never from the developer's environment. Without a
/// Postgres connection string the database setting points nowhere: fine for tests that never reach a handler that
/// queries it (auth failures, startup checks).
/// </summary>
public sealed class ApiFactory(string? postgres = null, string signingKey = ApiFactory.SigningKey) : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-signing-key-with-at-least-32-characters!";
    public const string AdminPassword = "admin-test-password";
    public const string ViewerPassword = "viewer-test-password";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Postgres", postgres ?? "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none");
        builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1");
        builder.UseSetting("RabbitMQ:Host", "127.0.0.1");
        builder.UseSetting("RabbitMQ:Username", "none");
        builder.UseSetting("RabbitMQ:Password", "none");
        builder.UseSetting("Jwt:SigningKey", signingKey);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Seed:ViewerPassword", ViewerPassword);
    }
}

/// <summary>A clock stopped at a given instant, for tokens issued in the past.</summary>
public sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>A theory that needs a real PostgreSQL; skipped unless <c>SCRAPER_TEST_POSTGRES</c> is set.</summary>
public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(PostgresDatabase.AdminConnectionString))
        {
            Skip = $"Set {PostgresDatabase.Variable} to run Postgres-backed tests.";
        }
    }
}
