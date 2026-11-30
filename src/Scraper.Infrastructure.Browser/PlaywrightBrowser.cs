using Microsoft.Playwright;

namespace Scraper.Infrastructure.Browser;

/// <summary>
/// The worker's one headless Chromium and its one browser context, reused for every navigation (ADR 0005): shared
/// assets stay cached and no navigation pays for a browser start. Started lazily, so a worker that only crawls HTTP sites
/// never starts Chromium; started again if it disconnects (crash, killed process). Images, fonts and media are aborted:
/// they aren't content, and blocking them spares the site and us the bandwidth.
/// </summary>
public sealed class PlaywrightBrowser(BrowserOptions options) : IAsyncDisposable
{
    private static readonly HashSet<string> BlockedResourceTypes = ["image", "font", "media"];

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
            await _context.RouteAsync("**/*", route => BlockedResourceTypes.Contains(route.Request.ResourceType)
                ? route.AbortAsync()
                : route.ContinueAsync());
            return _context;
        }
        finally
        {
            _lock.Release();
        }
    }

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
