using System.Net.Http.Json;
using Scraper.Contracts;
using Scraper.Domain.Users;
using Scraper.Infrastructure.Tests;

namespace Scraper.Api.Tests;

/// <summary><c>GET /sites</c> over the sites the migrations seed.</summary>
public sealed class SiteTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    private ApiFactory? _factory;

    public Task InitializeAsync()
    {
        if (!string.IsNullOrEmpty(database.ConnectionString))
        {
            _factory = new ApiFactory(database.ConnectionString);
        }
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task Lists_the_seeded_sites_by_id_with_their_crawl_settings()
    {
        var sites = await _factory!.ClientAs(UserRole.Viewer).GetFromJsonAsync<List<SiteSummary>>("/sites");

        Assert.NotNull(sites);
        Assert.Equal(sites.Select(s => s.Id).Order(StringComparer.Ordinal), sites.Select(s => s.Id));
        Assert.Contains("jenkins-community", sites.Select(s => s.Id));
        var docs = sites.Single(s => s.Id == "jenkins-io");
        Assert.Equal(("Http", 1m, 300), (docs.FetchMode, docs.RequestsPerSecond, docs.MaxPages));
        Assert.StartsWith("https://www.jenkins.io", docs.BaseUrl, StringComparison.Ordinal);
        var hub = sites.Single(s => s.Id == "artifacthub");
        Assert.Equal(("Browser", 0.2m), (hub.FetchMode, hub.RequestsPerSecond));
    }
}
