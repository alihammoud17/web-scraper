using Scraper.Application.Search;

namespace Scraper.Application.Tests;

public class SnippetsTests
{
    [Fact]
    public void Encodes_the_text_then_turns_the_markers_into_mark_tags()
    {
        var html = Snippets.ToHtml($"<b>use</b> {Snippets.Start}withCredentials{Snippets.Stop} & \"quotes\"");

        Assert.Equal("&lt;b&gt;use&lt;/b&gt; <mark>withCredentials</mark> &amp; &quot;quotes&quot;", html);
    }

    [Fact]
    public void The_options_use_the_markers_and_two_short_fragments()
    {
        Assert.Contains($"StartSel={Snippets.Start}", Snippets.HeadlineOptions, StringComparison.Ordinal);
        Assert.Contains("MaxFragments=2", Snippets.HeadlineOptions, StringComparison.Ordinal);
    }
}
