using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Scraper.Infrastructure.Browser;

/// <summary>
/// The worker's one headless Chromium and its one browser context, reused for every navigation (ADR 0005): shared
/// assets stay cached and no navigation pays for a browser start. Started lazily, so a worker that only crawls HTTP sites
/// never starts Chromium; started again if it disconnects (crash, killed process). Images, fonts and media are aborted:
/// they aren't content, and blocking them spares the site and us the bandwidth. Requests a page's own script makes to a
/// path robots.txt disallows are aborted too: Artifact Hub's robots.txt (since 2026-12) disallows its package-view
/// counter, which its app calls on every package page.
/// </summary>
public sealed class PlaywrightBrowser(BrowserOptions options) : IAsyncDisposable
{
    private static readonly HashSet<string> BlockedResourceTypes = ["image", "font", "media"];

    /// <summary>Artifact Hub's robots.txt rule <c>Disallow: /api/v1/packages/*/*/views$</c>, as a path pattern.</summary>
    private static readonly Regex DisallowedPath = new("^/api/v1/packages/.*/.*/views$", RegexOptions.CultureInvariant);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IBrowserContext? _context;

    /// <summary>Whether Chromium has been started (for tests: HTTP-only work must not start it).</summary>
    public bool IsStarted => _browser is not null;

    public async Task<IBrowserContext> GetContextAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_context is not null && _browser is { IsConnected: true })
            {
                return _context;
            }
            await CloseBrowserAsync();
            _playwright ??= await Playwright.CreateAsync();
            // Docker gives /dev/shm only 64 MB, which crashes Chromium; this flag makes it use /tmp instead (no ipc: host).
            _browser = await _playwright.Chromium.LaunchAsync(new() { Headless = true, Args = ["--disable-dev-shm-usage"] });
            _context = await _browser.NewContextAsync(new()
            {
                UserAgent = options.UserAgent,
                Locale = "en-US",
                ServiceWorkers = ServiceWorkerPolicy.Block, // so every request passes through the route below
            });
            await _context.RouteAsync("**/*", route => IsBlocked(route.Request.ResourceType, route.Request.Url)
                ? route.AbortAsync()
                : route.ContinueAsync());
            return _context;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Whether a request from a rendered page is aborted: images, fonts, media, or a robots.txt-disallowed path.</summary>
    public static bool IsBlocked(string resourceType, string url) =>
        BlockedResourceTypes.Contains(resourceType)
        || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && DisallowedPath.IsMatch(uri.AbsolutePath + uri.Query));

    public async ValueTask DisposeAsync()
    {
        await CloseBrowserAsync();
        _playwright?.Dispose();
        _lock.Dispose();
    }

    private async Task CloseBrowserAsync()
    {
        var browser = _browser;
        _context = null;
        _browser = null;
        if (browser is null)
        {
            return;
        }
        try
        {
            await browser.CloseAsync();
        }
        catch (PlaywrightException)
        {
            // Already gone (crashed or killed): nothing left to close.
        }
    }
}
