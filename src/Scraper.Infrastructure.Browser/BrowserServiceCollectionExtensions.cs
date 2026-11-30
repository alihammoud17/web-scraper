using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Application.Crawling;

namespace Scraper.Infrastructure.Browser;

public static class BrowserServiceCollectionExtensions
{
    /// <summary>
    /// The headless-browser fetcher for <see cref="Domain.Sites.FetchMode.Browser"/> sites. Worker only (it is the only
    /// project that references Playwright). Needs <c>AddCrawler</c> for the site catalog and the shared rate limiter.
    /// </summary>
    public static IServiceCollection AddBrowserFetching(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(BrowserOptions.FromConfiguration(configuration));
        services.AddSingleton<PlaywrightBrowser>();
        services.AddSingleton<IBrowserFetcher, PlaywrightFetcher>();
        return services;
    }
}
