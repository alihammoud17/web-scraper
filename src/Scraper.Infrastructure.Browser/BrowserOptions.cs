using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Scraper.Infrastructure.Browser;

/// <summary>Settings of the headless browser. No new environment variables: they reuse the crawler's own.</summary>
public sealed class BrowserOptions
{
    /// <summary>Sent with every navigation (<c>Crawler__UserAgent</c>), the same bot identity as plain HTTP fetches.</summary>
    public required string UserAgent { get; init; }

    /// <summary>
    /// One navigation's deadline: loading the page (<c>DOMContentLoaded</c>) plus waiting for the site's render-ready
    /// selector, counted from the moment the page is open (starting the browser on the first fetch isn't part of it).
    /// Reuses <c>Crawler__AttemptTimeoutSeconds</c> (default 30 s): one attempt, whatever the fetcher.
    /// </summary>
    public TimeSpan NavigationTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Largest rendered page accepted, the same 10 MB limit as the HTTP fetcher's responses.</summary>
    public long MaxContentBytes { get; init; } = 10 * 1024 * 1024;

    public static BrowserOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var userAgent = configuration["Crawler:UserAgent"];
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            throw new InvalidOperationException("Crawler__UserAgent is not set.");
        }
        var timeout = int.TryParse(configuration["Crawler:AttemptTimeoutSeconds"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.FromSeconds(30);
        return new BrowserOptions { UserAgent = userAgent, NavigationTimeout = timeout };
    }
}
