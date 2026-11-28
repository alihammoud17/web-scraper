using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Infrastructure.Crawling;
using Scraper.Infrastructure.Persistence;

namespace Scraper.Infrastructure.Tests;

/// <summary>The catalog against the migrated, seeded <c>sites</c> table: both TestSite profiles resolve by authority.</summary>
public sealed class SiteCatalogTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    private ServiceProvider? _services;

    [PostgresFact]
    public async Task Both_test_site_profiles_resolve_by_authority_with_their_own_limits()
    {
        var catalog = CreateCatalog();

        var testsite = await catalog.FindByAuthorityAsync("testsite:8080", CancellationToken.None);
        var bench = await catalog.FindByAuthorityAsync("testsite-bench:8080", CancellationToken.None);

        Assert.Equal("testsite", testsite?.Id);
        Assert.Equal(5m, testsite?.RateLimit.RequestsPerSecond);
        Assert.Equal("testsite-bench", bench?.Id);
        Assert.Equal(200m, bench?.RateLimit.RequestsPerSecond);
    }

    [PostgresFact]
    public async Task Both_test_site_profiles_resolve_by_id()
    {
        var catalog = CreateCatalog();

        Assert.Equal("http://testsite:8080/", (await catalog.FindByIdAsync("testsite", CancellationToken.None))?.BaseUrl.Value);
        Assert.Equal("http://testsite-bench:8080/", (await catalog.FindByIdAsync("testsite-bench", CancellationToken.None))?.BaseUrl.Value);
    }

    [PostgresFact]
    public async Task An_unknown_authority_is_not_a_site()
    {
        Assert.Null(await CreateCatalog().FindByAuthorityAsync("testsite:9999", CancellationToken.None));
    }

    public void Dispose() => _services?.Dispose();

    private SiteCatalog CreateCatalog()
    {
        _services = new ServiceCollection()
            .AddDbContext<ScraperDbContext>(options => options.UseNpgsql(database.ConnectionString))
            .BuildServiceProvider();
        return new SiteCatalog(_services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
    }
}
