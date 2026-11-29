using Scraper.Domain.Urls;

namespace Scraper.Domain.Tests;

public class NormalizedUrlTests
{
    [Theory]
    [InlineData("HTTP://WWW.Jenkins.IO/Doc/Book", "http://www.jenkins.io/Doc/Book")]
    [InlineData("https://example.com:443/a", "https://example.com/a")]
    [InlineData("http://example.com:80/a", "http://example.com/a")]
    [InlineData("https://example.com:8080/a", "https://example.com:8080/a")]
    [InlineData("https://example.com/a#comments", "https://example.com/a")]
    [InlineData("https://example.com/a/", "https://example.com/a/")] // the trailing slash is kept (P8)
    [InlineData("https://example.com", "https://example.com/")]
    [InlineData("https://example.com/", "https://example.com/")]
    [InlineData("https://example.com/a/../b/./c", "https://example.com/b/c")]
    [InlineData("https://example.com/a?", "https://example.com/a")]
    [InlineData("https://example.com/a?b=2&a=1", "https://example.com/a?a=1&b=2")]
    [InlineData("https://example.com/a?utm_source=x&b=2&UTM_medium=y&fbclid=z&gclid=w", "https://example.com/a?b=2")]
    [InlineData("https://example.com/a%2fb?q=%c3%a9", "https://example.com/a%2Fb?q=%C3%A9")]
    [InlineData("https://bücher.example/a", "https://xn--bcher-kva.example/a")]
    [InlineData("  https://example.com/a  ", "https://example.com/a")]
    public void Equivalent_forms_normalize_to_one_value(string input, string expected)
    {
        Assert.Equal(expected, NormalizedUrl.Create(input).Value);
    }

    [Theory]
    [InlineData("HTTPS://Example.com:443/Path/?utm_campaign=1&z=1&a=2#top")]
    [InlineData("https://community.jenkins.io/c/using-jenkins/7")]
    [InlineData("https://example.com/a%2fb?q=%c3%a9")]
    public void Normalizing_twice_gives_the_same_value(string input)
    {
        var once = NormalizedUrl.Create(input);
        var twice = NormalizedUrl.Create(once.Value);

        Assert.Equal(once, twice);
    }

    [Fact]
    public void A_trailing_slash_makes_a_different_url_and_changes_how_relative_links_resolve()
    {
        Assert.NotEqual(NormalizedUrl.Create("https://www.jenkins.io/doc/book/pipeline"), NormalizedUrl.Create("https://www.jenkins.io/doc/book/pipeline/"));

        Assert.True(NormalizedUrl.TryCreate("../getting-started", new Uri(NormalizedUrl.Create("https://www.jenkins.io/doc/book/pipeline/jenkinsfile/").Value), out var url));
        Assert.Equal("https://www.jenkins.io/doc/book/pipeline/getting-started", url.Value);
    }

    [Fact]
    public void Path_case_is_kept()
    {
        Assert.Equal("https://www.jenkins.io/doc/Book/Pipeline", NormalizedUrl.Create("https://www.jenkins.io/doc/Book/Pipeline").Value);
    }

    [Theory]
    [InlineData("/c/using-jenkins/8", "https://community.jenkins.io/c/using-jenkins/8")]
    [InlineData("8", "https://community.jenkins.io/c/using-jenkins/8")]
    [InlineData("../latest", "https://community.jenkins.io/c/latest")]
    [InlineData("https://other.example/x", "https://other.example/x")]
    public void Relative_href_resolves_against_the_base(string href, string expected)
    {
        var baseUri = new Uri("https://community.jenkins.io/c/using-jenkins/7");

        Assert.True(NormalizedUrl.TryCreate(href, baseUri, out var url));
        Assert.Equal(expected, url.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/c/using-jenkins/8")]
    [InlineData("c/using-jenkins/8")]
    [InlineData("ftp://example.com/file")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:secret@example.com/a")]
    public void Rejects_urls_that_are_not_crawlable(string input)
    {
        Assert.False(NormalizedUrl.TryCreate(input, null, out _));
        Assert.Throws<ArgumentException>(() => NormalizedUrl.Create(input));
    }

    [Fact]
    public void Rejects_javascript_href_even_with_a_base()
    {
        Assert.False(NormalizedUrl.TryCreate("javascript:void(0)", new Uri("https://example.com/"), out _));
    }

    [Fact]
    public void Rejects_urls_longer_than_the_maximum()
    {
        var url = "https://example.com/" + new string('a', NormalizedUrl.MaxLength);

        Assert.False(NormalizedUrl.TryCreate(url, null, out _));
    }

    [Fact]
    public void Equal_urls_are_equal_values()
    {
        var a = NormalizedUrl.Create("https://Example.com/a?b=1&a=2");
        var b = NormalizedUrl.Create("https://example.com/a?a=2&b=1#x"); // host case, query order, fragment

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.Equal(a.Value, a.ToString());
    }

    [Theory]
    [InlineData("https://community.jenkins.io/latest?page=2&no_definitions=true", "https", "community.jenkins.io", "community.jenkins.io", "/latest", "/latest?no_definitions=true&page=2")]
    [InlineData("http://testsite:8080/pages/1", "http", "testsite", "testsite:8080", "/pages/1", "/pages/1")]
    [InlineData("https://Example.com:443", "https", "example.com", "example.com", "/", "/")]
    public void Exposes_its_parts(string input, string scheme, string host, string authority, string path, string pathAndQuery)
    {
        var url = NormalizedUrl.Create(input);

        Assert.Equal(scheme, url.Scheme);
        Assert.Equal(host, url.Host);
        Assert.Equal(authority, url.Authority);
        Assert.Equal(path, url.Path);
        Assert.Equal(pathAndQuery, url.PathAndQuery);
    }

    [Fact]
    public void Reading_a_part_does_not_change_equality()
    {
        var a = NormalizedUrl.Create("https://example.com/a");
        var b = NormalizedUrl.Create("https://example.com/a");

        _ = a.Host;

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }
}
