using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scraper.Application.Crawling;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Browser.Tests;

/// <summary>TestSite's /js pages on a free loopback port, plus a site config, a catalog and a counting rate limiter.</summary>
public sealed class JsTestSite : IAsyncDisposable
{
    private readonly WebApplication _app;

    private JsTestSite(WebApplication app, JsPages pages, string baseUrl)
    {
        _app = app;
        Pages = pages;
        BaseUrl = baseUrl;
        Site = new SiteConfig(
            "testsite-browser", "Browser test site", NormalizedUrl.Create(baseUrl), [NormalizedUrl.Create(baseUrl + "js/1")], ["/js"],
            FetchMode.Browser, new RateLimit(200m), maxDepth: 2, maxPages: 50, renderReadySelector: "#links a");
    }

    public JsPages Pages { get; }

    public string BaseUrl { get; }

    public SiteConfig Site { get; }

    public CountingRateLimiter Limiter { get; } = new();

    public static async Task<JsTestSite> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var pages = new JsPages();
        pages.Map(app);
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new JsTestSite(app, pages, address.TrimEnd('/') + "/");
    }

    public NormalizedUrl Url(string path) => NormalizedUrl.Create(BaseUrl + path.TrimStart('/'));

    public PlaywrightFetcher Fetcher(PlaywrightBrowser browser) =>
        new(browser, new Catalog(Site), Limiter, new BrowserOptions { UserAgent = Options.UserAgent, NavigationTimeout = Options.NavigationTimeout });

    public static BrowserOptions Options { get; } = new() { UserAgent = "ScraperTestBot/1.0 (+tests)", NavigationTimeout = TimeSpan.FromSeconds(5) };

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private sealed class Catalog(SiteConfig site) : ISiteCatalog
    {
        public Task<SiteConfig?> FindByAuthorityAsync(string authority, CancellationToken cancellationToken) =>
            Task.FromResult(site.BaseUrl.Authority == authority ? site : null);

        public Task<SiteConfig?> FindByIdAsync(string siteId, CancellationToken cancellationToken) =>
            Task.FromResult(site.Id == siteId ? site : null);
    }
}

/// <summary>Counts the tokens taken: the browser fetcher must take exactly one per navigation.</summary>
public sealed class CountingRateLimiter : IRateLimiter
{
    private int _tokens;

    public int Tokens => _tokens;

    public Task AcquireAsync(string authority, RateLimit limit, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _tokens);
        return Task.CompletedTask;
    }
}
