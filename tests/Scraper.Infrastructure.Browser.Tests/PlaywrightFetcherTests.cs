using System.Diagnostics;
using System.Text.RegularExpressions;
using Scraper.Application.Crawling;

namespace Scraper.Infrastructure.Browser.Tests;

/// <summary>The browser fetcher against TestSite's /js pages, in a real headless Chromium. No live sites.</summary>
public sealed partial class PlaywrightFetcherTests : IAsyncLifetime
{
    private JsTestSite _site = null!;
    private PlaywrightBrowser _browser = null!;

    public async Task InitializeAsync()
    {
        _site = await JsTestSite.StartAsync();
        _browser = new PlaywrightBrowser(JsTestSite.Options);
    }

    public async Task DisposeAsync()
    {
        await _browser.DisposeAsync();
        await _site.DisposeAsync();
    }

    [BrowserFact]
    public async Task Links_inserted_by_script_exist_only_in_the_rendered_page()
    {
        using var http = new HttpClient();
        var raw = await http.GetStringAsync(new Uri(_site.Url("/js/1").Value));

        var rendered = await _site.Fetcher(_browser).FetchAsync(new FetchRequest(_site.Url("/js/1")), CancellationToken.None);

        Assert.Empty(JsLinks().Matches(raw)); // plain HTTP sees an empty #links list
        Assert.Equal(200, rendered.StatusCode);
        Assert.Equal(["/js/2", "/js/3"], JsLinks().Matches(rendered.Body!).Select(m => m.Groups[1].Value).Distinct());
        Assert.Contains("html", rendered.Headers["content-type"], StringComparison.Ordinal);
        Assert.Null(rendered.ETag); // no conditional requests for rendered pages
    }

    [BrowserFact]
    public async Task Images_are_blocked()
    {
        await _site.Fetcher(_browser).FetchAsync(new FetchRequest(_site.Url("/js/1")), CancellationToken.None);
        await Task.Delay(500); // the script adds the image right after the links

        Assert.Equal(1, _site.Pages.Hits("/js/1"));
        Assert.Equal(0, _site.Pages.Hits("/js/pixel.png"));
    }

    [BrowserFact]
    public async Task Every_navigation_takes_exactly_one_rate_limit_token()
    {
        var fetcher = _site.Fetcher(_browser);

        await fetcher.FetchAsync(new FetchRequest(_site.Url("/js/1")), CancellationToken.None);
        await fetcher.FetchAsync(new FetchRequest(_site.Url("/js/2")), CancellationToken.None);

        Assert.Equal(2, _site.Limiter.Tokens); // the page's own sub-requests (the image, scripts) take none
    }

    [BrowserFact]
    public async Task A_page_that_never_renders_times_out_as_a_transient_failure()
    {
        var exception = await Assert.ThrowsAsync<TimeoutException>(() =>
            _site.Fetcher(_browser).FetchAsync(new FetchRequest(_site.Url("/js/static")), CancellationToken.None));

        Assert.Contains("/js/static", exception.Message, StringComparison.Ordinal);
    }

    [BrowserFact]
    public async Task An_error_status_is_returned_as_a_status()
    {
        var result = await _site.Fetcher(_browser).FetchAsync(new FetchRequest(_site.Url("/js/missing")), CancellationToken.None);

        Assert.Equal(404, result.StatusCode);
        Assert.Null(result.Body);
    }

    [BrowserFact]
    public async Task A_challenge_is_permanent_and_the_host_gets_no_further_navigation()
    {
        var fetcher = _site.Fetcher(_browser);

        var first = await Assert.ThrowsAsync<BotChallengeException>(() =>
            fetcher.FetchAsync(new FetchRequest(_site.Url("/js/challenge")), CancellationToken.None));
        var second = await Assert.ThrowsAsync<BotChallengeException>(() =>
            fetcher.FetchAsync(new FetchRequest(_site.Url("/js/1")), CancellationToken.None));

        Assert.Contains("Just a moment", first.Evidence, StringComparison.Ordinal);
        Assert.Contains("earlier on this host", second.Evidence, StringComparison.Ordinal);
        Assert.Equal(0, _site.Pages.Hits("/js/1")); // refused without a request
        Assert.Equal(1, _site.Limiter.Tokens);       // and without a token
    }

    [BrowserFact]
    public async Task A_server_redirect_is_reported_with_its_target_and_no_body()
    {
        var result = await _site.Fetcher(_browser).FetchAsync(new FetchRequest(_site.Url("/js/redirect/3")), CancellationToken.None);

        Assert.True(result.IsRedirect);
        Assert.Equal(301, result.StatusCode);
        Assert.Equal(_site.Url("/js/3").Value, result.RedirectLocation);
        Assert.Null(result.Body);
    }

    [BrowserFact]
    public async Task A_client_side_redirect_is_reported_too()
    {
        var result = await _site.Fetcher(_browser).FetchAsync(new FetchRequest(_site.Url("/js/client-redirect")), CancellationToken.None);

        Assert.True(result.IsRedirect);
        Assert.Equal(_site.Url("/js/2").Value, result.RedirectLocation);
    }

    [BrowserFact]
    public async Task Chromium_starts_only_on_the_first_browser_fetch()
    {
        Assert.False(_browser.IsStarted);

        await _site.Fetcher(_browser).FetchAsync(new FetchRequest(_site.Url("/js/1")), CancellationToken.None);

        Assert.True(_browser.IsStarted);
    }

    [BrowserFact]
    public async Task A_cold_browser_start_does_not_count_against_the_navigation_deadline()
    {
        // The deadline and FetchResult.Elapsed share one stopwatch. On the first fetch the browser starts (Playwright
        // driver, Chromium, context: hundreds of ms, seconds on a busy CI runner); that time must not be part of it, or
        // a slow start eats the navigation's deadline (CI: "took longer than 5 s: Timeout 210ms exceeded" on /js/1).
        var fetcher = _site.Fetcher(_browser);
        Assert.False(_browser.IsStarted);

        var wall = Stopwatch.StartNew();
        var cold = await fetcher.FetchAsync(new FetchRequest(_site.Url("/js/1")), CancellationToken.None);
        var startUp = wall.Elapsed - cold.Elapsed; // what the fetch spent outside its deadline

        Assert.True(_browser.IsStarted);
        Assert.Equal(200, cold.StatusCode);
        Assert.True(startUp >= TimeSpan.FromMilliseconds(50),
            $"the first fetch took {wall.Elapsed.TotalMilliseconds:0} ms, {cold.Elapsed.TotalMilliseconds:0} ms of it inside the deadline: browser start-up counted against it");
    }

    [GeneratedRegex("""<a href="(/js/\d+)">""")]
    private static partial Regex JsLinks();
}
