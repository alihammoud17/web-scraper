namespace Scraper.Infrastructure.Browser.Tests;

/// <summary>Which requests a rendered page may make; no browser needed, so these always run.</summary>
public class PlaywrightBrowserTests
{
    [Theory]
    [InlineData("image")]
    [InlineData("font")]
    [InlineData("media")]
    public void Images_fonts_and_media_are_blocked(string resourceType)
    {
        Assert.True(PlaywrightBrowser.IsBlocked(resourceType, "https://artifacthub.io/static/logo.svg"));
    }

    [Fact]
    public void Artifact_hubs_view_counter_is_blocked()
    {
        // The POST its app sends after a package page has been visible for a few seconds (robots.txt disallows it).
        Assert.True(PlaywrightBrowser.IsBlocked("fetch",
            "https://artifacthub.io/api/v1/packages/0a1b2c3d-4e5f-6789-abcd-ef0123456789/0.9.0/views"));
    }

    [Theory]
    [InlineData("document", "https://artifacthub.io/packages/tekton-task/tekton-catalog-tasks/git-clone")]
    [InlineData("fetch", "https://artifacthub.io/api/v1/packages/tekton-task/tekton-catalog-tasks/git-clone")]
    [InlineData("fetch", "https://artifacthub.io/api/v1/packages/0a1b2c3d/views")] // the stats read: not disallowed
    [InlineData("fetch", "https://artifacthub.io/api/v1/packages/0a1b2c3d/0.9.0/views?x=1")] // "$" anchors the end
    [InlineData("script", "http://testsite-browser:8080/js/app.js")]
    public void Content_and_allowed_requests_continue(string resourceType, string url)
    {
        Assert.False(PlaywrightBrowser.IsBlocked(resourceType, url));
    }
}
