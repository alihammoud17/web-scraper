namespace Scraper.Infrastructure.Browser.Tests;

/// <summary>Challenge detection from its inputs; no browser needed, so these always run.</summary>
public class BrowserChallengeTests
{
    private static readonly Dictionary<string, string> NoHeaders = [];

    [Theory]
    [InlineData("Just a moment...")]
    [InlineData("Attention Required! | Cloudflare")]
    public void Challenge_titles_are_detected(string title)
    {
        Assert.NotNull(BrowserChallenge.Detect(title, NoHeaders, hasChallengeElement: false));
    }

    [Fact]
    public void The_cloudflare_mitigation_header_is_detected()
    {
        Assert.Equal("cf-mitigated: challenge header",
            BrowserChallenge.Detect("Artifact Hub", new Dictionary<string, string> { ["cf-mitigated"] = "challenge" }, hasChallengeElement: false));
    }

    [Fact]
    public void A_challenge_form_or_captcha_frame_is_detected()
    {
        Assert.NotNull(BrowserChallenge.Detect("Artifact Hub", NoHeaders, hasChallengeElement: true));
    }

    [Theory]
    [InlineData("Artifact Hub")]
    [InlineData("git-clone 0.10.0 · tektoncd-legacy/tekton-catalog-tasks")]
    [InlineData("Moments in CI history")]
    public void Normal_pages_are_not_challenges(string title)
    {
        Assert.Null(BrowserChallenge.Detect(title, NoHeaders, hasChallengeElement: false));
    }
}
