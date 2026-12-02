using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Playwright;
using Scraper.Application.Crawling;
using Scraper.Domain.Sites;
using Scraper.Domain.Urls;

namespace Scraper.Infrastructure.Browser;

/// <summary>
/// Fetches a page of a JS-rendered site in headless Chromium and returns the rendered DOM (ADR 0005, ADR 0015).
/// <list type="number">
/// <item>One rate-limit token per navigation, from the same shared bucket as HTTP fetches. The page's own sub-requests
/// (scripts, API calls) aren't counted; the site's low rate covers them.</item>
/// <item>Load until <c>DOMContentLoaded</c>, then wait for the site's <see cref="SiteConfig.RenderReadySelector"/>, within
/// one deadline. Never "network idle".</item>
/// <item>A bot challenge throws <see cref="BotChallengeException"/> (permanent), and this worker sends no further
/// navigation to that host.</item>
/// <item>A redirect (HTTP, or the page changing its own URL) is reported with the final URL and no body, so the target
/// goes through scope, robots.txt and the rate limit like any URL.</item>
/// <item>Failures map onto the types <c>FailureClassifier</c> already knows: timeouts → <see cref="TimeoutException"/>,
/// browser and network errors → <see cref="HttpRequestException"/> (both transient). Error statuses (429, 503, 404) are
/// returned as statuses, so the retry policy treats them exactly as for HTTP.</item>
/// </list>
/// No conditional requests: a 304 would describe the app shell, not the data the page loads.
/// </summary>
public sealed class PlaywrightFetcher(PlaywrightBrowser browser, ISiteCatalog sites, IRateLimiter limiter, BrowserOptions options) : IBrowserFetcher
{
    private readonly ConcurrentDictionary<string, string> _challengedHosts = new();

    public async Task<FetchResult> FetchAsync(FetchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var url = request.Url;
        var uri = new Uri(url.Value);
        var site = await sites.FindByAuthorityAsync(url.Authority, cancellationToken) ?? throw new UnknownSiteException(url.Authority);
        if (string.IsNullOrWhiteSpace(site.RenderReadySelector))
        {
            throw new InvalidOperationException($"Site '{site.Id}' has no render-ready selector, so it can't be fetched in the browser.");
        }
        if (_challengedHosts.TryGetValue(url.Authority, out var earlier))
        {
            throw new BotChallengeException(uri, $"earlier on this host: {earlier}; no further navigation");
        }

        await limiter.AcquireAsync(url.Authority, site.RateLimit, cancellationToken); // one token per navigation
        var context = await NewContextAsync(cancellationToken);
        IPage page;
        try
        {
            page = await context.NewPageAsync();
        }
        catch (PlaywrightException exception)
        {
            throw new HttpRequestException($"The browser could not open a page for {url}: {exception.Message}", exception);
        }

        // The deadline covers the navigation only. The first fetch also starts the browser (Playwright driver, Chromium,
        // context), which takes seconds on a busy machine and is bounded by Playwright's own launch timeout; counting it
        // here left the first navigation a fraction of its deadline.
        var stopwatch = Stopwatch.StartNew();

        // Playwright calls take no cancellation token: closing the page aborts whatever it is waiting for.
        await using var abort = cancellationToken.Register(() => _ = page.CloseAsync());
        try
        {
            return await NavigateAsync(page, url, uri, site.RenderReadySelector, stopwatch, cancellationToken);
        }
        catch (Exception exception) when (exception is PlaywrightException or TimeoutException && cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (TimeoutException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Playwright reports its own timeouts as System.TimeoutException; rethrown with the URL and the deadline.
            throw new TimeoutException($"Rendering {url} took longer than {options.NavigationTimeout.TotalSeconds:0} s: {exception.Message}", exception);
        }
        catch (PlaywrightException exception)
        {
            throw new HttpRequestException($"Browser navigation to {url} failed: {exception.Message}", exception);
        }
        finally
        {
            await ClosePageAsync(page);
        }
    }

    private async Task<FetchResult> NavigateAsync(
        IPage page, NormalizedUrl url, Uri uri, string readySelector, Stopwatch stopwatch, CancellationToken cancellationToken)
    {
        var response = await page.GotoAsync(url.Value, new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = Remaining(stopwatch) })
            ?? throw new HttpRequestException($"The browser got no response for {url}.");
        var headers = new Dictionary<string, string>(await response.AllHeadersAsync(), StringComparer.OrdinalIgnoreCase);

        if (response.Status is < 200 or > 299)
        {
            // A challenge page usually comes with 403 or 503; everything else is returned as a status for the retry policy.
            await ThrowIfChallengeAsync(page, uri, headers);
            return new FetchResult(response.Status, headers, Body: null, ETag: null, LastModified: null, RedirectLocation: null,
                RetryAfterOf(headers), stopwatch.Elapsed);
        }

        try
        {
            await page.WaitForSelectorAsync(readySelector, new() { State = WaitForSelectorState.Attached, Timeout = Remaining(stopwatch) });
        }
        catch (TimeoutException)
        {
            await ThrowIfChallengeAsync(page, uri, headers); // a challenge never shows the site's content
            throw;
        }
        await ThrowIfChallengeAsync(page, uri, headers);

        // Redirected, by the server (Chromium follows those itself) or by the page's own script: report the final URL.
        if (response.Request.RedirectedFrom is not null || !IsSameUrl(page.Url, url))
        {
            var status = await FirstRedirectStatusAsync(response.Request) ?? 302;
            return new FetchResult(status, headers, Body: null, ETag: null, LastModified: null, RedirectLocation: page.Url,
                RetryAfter: null, stopwatch.Elapsed);
        }

        var body = await page.ContentAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (Encoding.UTF8.GetByteCount(body) > options.MaxContentBytes)
        {
            throw new ResponseTooLargeException(uri, options.MaxContentBytes);
        }
        headers["content-type"] = "text/html; charset=utf-8"; // the rendered DOM, whatever the shell was served as
        return new FetchResult(response.Status, headers, body, ETag: null, LastModified: null, RedirectLocation: null, RetryAfter: null,
            stopwatch.Elapsed);
    }

    private async Task ThrowIfChallengeAsync(IPage page, Uri uri, IReadOnlyDictionary<string, string> headers)
    {
        var title = await page.TitleAsync();
        var hasElement = await page.Locator(BrowserChallenge.ElementSelector).CountAsync() > 0;
        if (BrowserChallenge.Detect(title, headers, hasElement) is { } evidence)
        {
            _challengedHosts.TryAdd(uri.Authority, evidence);
            throw new BotChallengeException(uri, evidence);
        }
    }

    private async Task<IBrowserContext> NewContextAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await browser.GetContextAsync(cancellationToken);
        }
        catch (PlaywrightException exception)
        {
            throw new HttpRequestException($"The headless browser could not start: {exception.Message}", exception);
        }
    }

    private float Remaining(Stopwatch stopwatch) =>
        (float)Math.Max(1, (options.NavigationTimeout - stopwatch.Elapsed).TotalMilliseconds);

    private static bool IsSameUrl(string actual, NormalizedUrl expected) =>
        NormalizedUrl.TryCreate(actual, null, out var normalized) && normalized == expected;

    private static async Task<int?> FirstRedirectStatusAsync(IRequest finalRequest)
    {
        var first = finalRequest;
        while (first.RedirectedFrom is { } previous)
        {
            first = previous;
        }
        return first == finalRequest ? null : (await first.ResponseAsync())?.Status;
    }

    private static TimeSpan? RetryAfterOf(IReadOnlyDictionary<string, string> headers)
    {
        if (!headers.TryGetValue("retry-after", out var value))
        {
            return null;
        }
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
        {
            return TimeSpan.FromSeconds(seconds);
        }
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) && at > DateTimeOffset.UtcNow
            ? at - DateTimeOffset.UtcNow
            : null;
    }

    private static async Task ClosePageAsync(IPage page)
    {
        try
        {
            await page.CloseAsync();
        }
        catch (PlaywrightException)
        {
            // The browser is gone; the next fetch starts a new one.
        }
    }
}
