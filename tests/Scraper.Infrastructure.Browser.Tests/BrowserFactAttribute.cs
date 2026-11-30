namespace Scraper.Infrastructure.Browser.Tests;

/// <summary>
/// A test that drives a real headless Chromium. Runs when <c>SCRAPER_TEST_BROWSER=1</c> and the browser for this
/// Microsoft.Playwright version is installed (CI installs it with <c>playwright.ps1 install --with-deps chromium</c>);
/// skipped otherwise.
/// </summary>
public sealed class BrowserFactAttribute : FactAttribute
{
    public const string Variable = "SCRAPER_TEST_BROWSER";

    public BrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(Variable) != "1")
        {
            Skip = $"Set {Variable}=1 (with Chromium installed for Playwright) to run headless-browser tests.";
        }
    }
}
