namespace Scraper.Application.Crawling;

/// <summary>
/// Fetches one URL of a JS-rendered site (<see cref="Domain.Sites.FetchMode.Browser"/>) by loading it in a headless browser
/// and returning the rendered DOM. Same contract as <see cref="IFetcher"/>: one rate-limit token per navigation, a
/// redirect is reported (never followed), and failures that should be retried are thrown as transient exceptions.
/// robots.txt is never fetched through it: <see cref="IRobotsPolicy"/> uses the plain HTTP <see cref="IFetcher"/>.
/// </summary>
public interface IBrowserFetcher
{
    Task<FetchResult> FetchAsync(FetchRequest request, CancellationToken cancellationToken);
}
