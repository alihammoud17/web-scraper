using Scraper.Domain.Sites;
using Scraper.Domain.Urls;

namespace Scraper.Domain.Tests;

/// <summary>Pagination-aware depth (P9): listing page → listing page stays at the same depth; every other link is +1.</summary>
public class PaginationDepthTests
{
    private const string Latest = "https://community.jenkins.io/latest";
    private const string Page2 = "https://community.jenkins.io/latest?no_definitions=true&page=2";
    private const string Category = "https://community.jenkins.io/c/using-jenkins/7";
    private const string CategoryPage3 = "https://community.jenkins.io/c/using-jenkins/7?page=3";
    private const string Topic = "https://community.jenkins.io/t/upgrade-jenkins/37561";

    private static readonly SiteConfig Forum = Site(maxDepth: 1, paginationPathPatterns: ["/latest", "/c/"]);

    [Theory]
    [InlineData(Latest, true)]
    [InlineData(Page2, true)]                                         // the form Discourse's "next" link uses
    [InlineData("https://community.jenkins.io/latest?page=600", true)]
    [InlineData(Category, true)]
    [InlineData(CategoryPage3, true)]
    [InlineData(Topic, false)]
    [InlineData("https://community.jenkins.io/latest-news", true)]   // robots syntax: a pattern is a prefix
    [InlineData("https://community.jenkins.io/categories", false)]
    public void Listing_pages_are_the_urls_matching_a_pagination_pattern(string url, bool listing)
    {
        Assert.Equal(listing, Forum.IsListingPage(NormalizedUrl.Create(url)));
    }

    [Theory]
    [InlineData(Latest, 0, Page2, 0)]           // the next page doesn't add a level
    [InlineData(Page2, 0, Category, 0)]         // nor does a category listing found on a listing
    [InlineData(Category, 0, CategoryPage3, 0)]
    [InlineData(Page2, 0, Topic, 1)]            // the topics a listing shows are one level down
    public void Listing_to_listing_keeps_the_depth_and_listing_to_topic_adds_one(string parent, int parentDepth, string child, int expected)
    {
        Assert.Equal(expected, Forum.ChildDepth(NormalizedUrl.Create(parent), parentDepth, NormalizedUrl.Create(child)));
    }

    [Fact]
    public void A_listing_linked_from_a_topic_is_one_level_deeper_so_topics_cannot_restart_the_pagination()
    {
        Assert.Null(Forum.ChildDepth(NormalizedUrl.Create(Topic), 1, NormalizedUrl.Create(Latest)));       // depth 2 > maxDepth 1
        Assert.Null(Forum.ChildDepth(NormalizedUrl.Create(Topic), 1, NormalizedUrl.Create("https://community.jenkins.io/t/other/1")));
    }

    [Fact]
    public void A_deep_listing_page_still_reaches_its_topics()
    {
        // Page 400 of the listing is still depth 0, so its topics are depth 1: within maxDepth 1.
        var page400 = NormalizedUrl.Create("https://community.jenkins.io/latest?page=400");

        Assert.Equal(1, Forum.ChildDepth(page400, 0, NormalizedUrl.Create(Topic)));
    }

    [Fact]
    public void Links_deeper_than_the_maximum_depth_have_no_depth()
    {
        var shallow = Site(maxDepth: 0, paginationPathPatterns: ["/latest"]);

        Assert.Equal(0, shallow.ChildDepth(NormalizedUrl.Create(Latest), 0, NormalizedUrl.Create(Page2)));
        Assert.Null(shallow.ChildDepth(NormalizedUrl.Create(Latest), 0, NormalizedUrl.Create(Topic)));
    }

    [Fact]
    public void Without_pagination_patterns_every_link_is_one_level_deeper()
    {
        var plain = Site(maxDepth: 3, paginationPathPatterns: null);

        Assert.False(plain.IsListingPage(NormalizedUrl.Create(Latest)));
        Assert.Equal(1, plain.ChildDepth(NormalizedUrl.Create(Latest), 0, NormalizedUrl.Create(Page2)));
        Assert.Equal(3, plain.ChildDepth(NormalizedUrl.Create(Page2), 2, NormalizedUrl.Create(Topic)));
        Assert.Null(plain.ChildDepth(NormalizedUrl.Create(Page2), 3, NormalizedUrl.Create(Topic)));
    }

    [Fact]
    public void Pagination_path_patterns_must_start_with_a_slash()
    {
        Assert.Throws<ArgumentException>(() => Site(maxDepth: 1, paginationPathPatterns: ["latest"]));
    }

    private static SiteConfig Site(int maxDepth, string[]? paginationPathPatterns) => new(
        "jenkins-community", "Forum", NormalizedUrl.Create("https://community.jenkins.io/"), [NormalizedUrl.Create(Latest)],
        ["/t", "/latest", "/c"], FetchMode.Http, new RateLimit(0.5m), maxDepth, maxPages: 600,
        excludedPathPatterns: ["/u/"], paginationPathPatterns: paginationPathPatterns);
}
