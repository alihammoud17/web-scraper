using Scraper.Domain.Sites;
using Scraper.Domain.Urls;

namespace Scraper.Domain.Tests;

public class SiteScopeTests
{
    private static readonly SiteConfig Docs = Site("https://www.jenkins.io/doc", "/doc");
    private static readonly SiteConfig WholeSite = Site("https://www.jenkins.io/");
    private static readonly SiteConfig TestSite = Site("http://testsite:8080/");

    [Theory]
    [InlineData("https://www.jenkins.io/doc")]
    [InlineData("https://www.jenkins.io/doc/book/pipeline/jenkinsfile")]
    [InlineData("https://www.jenkins.io/doc?page=2")]
    public void Urls_under_an_allowed_prefix_are_in_scope(string url)
    {
        Assert.True(Docs.IsInScope(NormalizedUrl.Create(url)));
    }

    [Theory]
    [InlineData("https://www.jenkins.io/")]                         // outside the prefix
    [InlineData("https://www.jenkins.io/docfoo")]                   // prefix must match whole segments
    [InlineData("https://www.jenkins.io/download")]
    [InlineData("https://plugins.jenkins.io/doc")]                  // other host
    [InlineData("http://www.jenkins.io/doc")]                       // other scheme
    public void Other_hosts_schemes_and_paths_are_out_of_scope(string url)
    {
        Assert.False(Docs.IsInScope(NormalizedUrl.Create(url)));
    }

    [Theory]
    [InlineData("https://www.jenkins.io/", true)]
    [InlineData("https://www.jenkins.io/blog/2026/11/27/plugin_month_november", true)]
    [InlineData("https://jenkins.io/blog/2026/11/27/plugin_month_november", false)]
    public void Empty_prefixes_mean_the_whole_site(string url, bool inScope)
    {
        Assert.Equal(inScope, WholeSite.IsInScope(NormalizedUrl.Create(url)));
    }

    [Theory]
    [InlineData("http://testsite:8080/pages/1", true)]
    [InlineData("http://testsite/pages/1", false)]
    [InlineData("http://testsite:9090/pages/1", false)]
    public void The_port_is_part_of_the_site(string url, bool inScope)
    {
        Assert.Equal(inScope, TestSite.IsInScope(NormalizedUrl.Create(url)));
    }

    [Theory]
    [InlineData("https://community.jenkins.io/t/some-topic/37561", true)]
    [InlineData("https://community.jenkins.io/latest?no_definitions=true&page=2", true)]
    [InlineData("https://community.jenkins.io/c/using-jenkins/7", true)]
    [InlineData("https://community.jenkins.io/u/someone", false)]              // personal data, even though robots.txt allows it
    [InlineData("https://community.jenkins.io/u/someone/activity", false)]
    [InlineData("https://community.jenkins.io/t/some-topic/37561.md", false)]  // per-topic alternates
    [InlineData("https://community.jenkins.io/t/some-topic/37561.rss", false)]
    [InlineData("https://community.jenkins.io/t/some-topic/37561/print", false)]
    [InlineData("https://community.jenkins.io/badges", false)]                // not under a prefix
    public void Excluded_path_patterns_take_urls_out_of_scope(string url, bool inScope)
    {
        var forum = new SiteConfig(
            "forum", "Forum", NormalizedUrl.Create("https://community.jenkins.io/"), [NormalizedUrl.Create("https://community.jenkins.io/latest")],
            ["/t", "/latest", "/c", "/u"], FetchMode.Http, new RateLimit(0.5m), 1, 500, ["/u/", "/t/*.md$", "/t/*.rss$", "/t/*/print"]);

        Assert.Equal(inScope, forum.IsInScope(NormalizedUrl.Create(url)));
    }

    [Fact]
    public void A_browser_site_needs_a_render_ready_selector()
    {
        var exception = Assert.Throws<ArgumentException>(() => new SiteConfig(
            "artifacthub", "Artifact Hub", NormalizedUrl.Create("https://artifacthub.io/"), [NormalizedUrl.Create("https://artifacthub.io/packages/search")],
            ["/packages"], FetchMode.Browser, new RateLimit(0.2m), 1, 160));
        Assert.Equal("renderReadySelector", exception.ParamName);

        var site = new SiteConfig(
            "artifacthub", "Artifact Hub", NormalizedUrl.Create("https://artifacthub.io/"), [NormalizedUrl.Create("https://artifacthub.io/packages/search")],
            ["/packages"], FetchMode.Browser, new RateLimit(0.2m), 1, 160, renderReadySelector: "[data-testid='readme']");
        Assert.Equal("[data-testid='readme']", site.RenderReadySelector);
        Assert.Null(Docs.RenderReadySelector); // HTTP sites don't need one
    }

    [Fact]
    public void Excluded_path_patterns_must_start_with_a_slash()
    {
        var url = NormalizedUrl.Create("https://community.jenkins.io/");
        Assert.Throws<ArgumentException>(() => new SiteConfig("forum", "Forum", url, [url], [], FetchMode.Http, new RateLimit(0.5m), 1, 10, ["u/"]));
    }

    private static SiteConfig Site(string baseUrl, params string[] prefixes)
    {
        var url = NormalizedUrl.Create(baseUrl);
        return new SiteConfig("test", "Test", url, [url], prefixes, FetchMode.Http, new RateLimit(1m), 2, 100);
    }
}
