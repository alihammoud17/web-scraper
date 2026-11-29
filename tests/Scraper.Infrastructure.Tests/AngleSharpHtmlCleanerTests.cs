using Scraper.Domain.Content;
using Scraper.Infrastructure.Content;

namespace Scraper.Infrastructure.Tests;

/// <summary>HTML cleaning (brief Task 1.5): what is removed, and which block each kind of content becomes.</summary>
public sealed class AngleSharpHtmlCleanerTests
{
    private readonly AngleSharpHtmlCleaner _cleaner = new();

    [Fact]
    public void Scripts_styles_navigation_footers_and_forms_are_removed()
    {
        var blocks = _cleaner.ToBlocks("""
            <html><head><style>p { color: red }</style><script>var tracking = 1;</script></head><body>
              <header><a href="/">Home</a></header>
              <nav><ul><li>Plugins</li><li>Guides</li></ul></nav>
              <p>Real content.</p>
              <noscript>Enable JavaScript</noscript>
              <form><input name="q"><button>Search</button></form>
              <footer><p>© Someone</p></footer>
            </body></html>
            """);

        Assert.Equal(["Paragraph: Real content."], Describe(blocks));
    }

    [Fact]
    public void Cookie_banners_ads_share_widgets_and_comment_sections_are_removed()
    {
        var blocks = _cleaner.ToBlocks("""
            <div id="cookie-banner"><p>We use cookies.</p></div>
            <div class="ad-slot sidebar"><p>Buy now!</p></div>
            <div class="social-share"><p>Share on X</p></div>
            <p>Kept paragraph.</p>
            <section id="comments"><h3>9 Comments</h3><p>Great plugin!</p></section>
            <div class="qa"><p>Does this work with JCasC?</p></div>
            """);

        Assert.Equal(["Paragraph: Kept paragraph."], Describe(blocks));
    }

    [Fact]
    public void Images_media_hidden_and_screen_reader_text_are_removed()
    {
        var blocks = _cleaner.ToBlocks("""
            <figure><img src="https://media.example/logo.png" alt="Logo"><figcaption>Logo preview</figcaption></figure>
            <picture><source srcset="a.webp"><img src="a.jpg"></picture>
            <span class="sr-only">Zoom image</span>
            <p aria-hidden="true">Decoration</p>
            <p hidden>Hidden</p>
            <svg><text>chart</text></svg>
            <p>Visible.</p>
            """);

        Assert.Equal(["Paragraph: Visible."], Describe(blocks));
        Assert.DoesNotContain(blocks.OfType<ContentBlock>(), b => (b.Text ?? "").Contains("logo.png", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_kind_of_content_becomes_its_own_block_in_document_order()
    {
        var blocks = _cleaner.ToBlocks("""
            <main>
              <h1>Pipeline Syntax</h1>
              <p>Declarative and Scripted.</p>
              <h2>Features</h2>
              <ul><li>Declarative</li><li>Scripted</li></ul>
              <ol><li>Install it</li><li>Configure it</li></ol>
              <pre><code class="language-ini">retries=3</code></pre>
            </main>
            """, "main");

        Assert.Equal(
            [
                "Heading1: Pipeline Syntax",
                "Paragraph: Declarative and Scripted.",
                "Heading2: Features",
                "List(unordered): Declarative | Scripted",
                "List(ordered): Install it | Configure it",
                "Code(ini): retries=3",
            ],
            Describe(blocks));
    }

    [Fact]
    public void Nested_lists_are_flattened_in_order()
    {
        var blocks = _cleaner.ToBlocks("<ul><li>Pipelines<ul><li>Declarative</li><li>Scripted</li></ul></li><li>Freestyle jobs</li></ul>");

        Assert.Equal(["List(unordered): Pipelines | Declarative | Scripted | Freestyle jobs"], Describe(blocks));
    }

    [Fact]
    public void A_table_keeps_its_header_rows_and_cells()
    {
        var blocks = _cleaner.ToBlocks("""
            <table><caption>Build times</caption>
              <thead><tr><th>Job</th><th>Time</th></tr></thead>
              <tbody><tr><td>build</td><td>1:04.365</td></tr><tr><td colspan="2">No data</td></tr></tbody>
            </table>
            """);

        var table = Assert.IsType<TableBlock>(Assert.Single(blocks));
        Assert.Equal("Build times", table.Caption);
        Assert.Equal(["Job", "Time"], table.Header);
        Assert.Equal(["build", "1:04.365"], table.Rows[0]);
        Assert.Equal(["No data", "No data"], table.Rows[1]); // colspan repeats the cell
    }

    [Fact]
    public void A_first_row_of_th_cells_is_the_header_without_thead()
    {
        var table = Assert.IsType<TableBlock>(Assert.Single(_cleaner.ToBlocks(
            "<table><tr><th>Stat</th><th>Value</th></tr><tr><td>Seats</td><td>2</td></tr></table>")));

        Assert.Equal(["Stat", "Value"], table.Header);
        Assert.Equal(["Seats", "2"], Assert.Single(table.Rows));
    }

    [Fact]
    public void A_definition_list_becomes_a_spec_value_table_captioned_by_its_heading()
    {
        var blocks = _cleaner.ToBlocks("""
            <section><h2>Technical Specifications</h2>
              <dl>
                <div><dt><svg></svg>Plugin</dt><dd>Git</dd></div>
                <div><dt>Version</dt><dd><span>5.2.1</span></dd></div>
              </dl>
            </section>
            """);

        Assert.Equal("Heading2: Technical Specifications", Describe(blocks)[0]);
        var table = Assert.IsType<TableBlock>(blocks[1]);
        Assert.Equal("Technical Specifications", table.Caption);
        Assert.Equal(["Spec", "Value"], table.Header);
        Assert.Equal([["Plugin", "Git"], ["Version", "5.2.1"]], table.Rows.Select(r => r.ToArray()).ToArray());
    }

    [Fact]
    public void A_definition_list_after_a_short_label_uses_the_label_as_caption()
    {
        var blocks = _cleaner.ToBlocks("""
            <h2>Performance</h2>
            <div><p>Build Statistics</p><dl><div><dt>Average duration</dt><dd>4 min</dd></div></dl></div>
            """);

        Assert.Equal("Build Statistics", Assert.IsType<TableBlock>(blocks[^1]).Caption);
    }

    [Fact]
    public void A_list_whose_items_hold_spec_lists_is_walked_as_sections()
    {
        var blocks = _cleaner.ToBlocks("""
            <h2>Buy</h2>
            <ol><li><div><dl><div><dt>Step 1</dt><dd>Install the plugin</dd></div><div><dt>Step 2</dt><dd>Restart Jenkins</dd></div></dl></div></li></ol>
            """);

        var table = Assert.IsType<TableBlock>(blocks[^1]);
        Assert.Equal("Buy", table.Caption);
        Assert.Equal([["Step 1", "Install the plugin"], ["Step 2", "Restart Jenkins"]], table.Rows.Select(r => r.ToArray()).ToArray());
    }

    [Fact]
    public void Text_from_neighbouring_elements_keeps_a_space_between_them()
    {
        var blocks = _cleaner.ToBlocks("<ul><li><div>Step 1</div><div>Install the plugin</div></li></ul>");

        Assert.Equal(["List(unordered): Step 1 Install the plugin"], Describe(blocks));
    }

    [Fact]
    public void A_caption_skips_a_description_sentence_and_uses_the_summary_label()
    {
        var blocks = _cleaner.ToBlocks("""
            <h2>Technical Specifications</h2>
            <details><summary>Advanced Stats</summary><p>Technical values are useful for comparisons.</p>
              <dl><dt>Retry count</dt><dd>3</dd></dl></details>
            """);

        Assert.Equal("Advanced Stats", Assert.IsType<TableBlock>(blocks[^1]).Caption);
    }

    [Fact]
    public void Tooltips_are_not_part_of_a_label()
    {
        var table = Assert.IsType<TableBlock>(Assert.Single(_cleaner.ToBlocks(
            """<dl><dt><span>Last build</span><span role="tooltip">Duration of the last successful build.</span></dt><dd>1:04.365</dd></dl>""")));

        Assert.Equal(["Last build", "1:04.365"], Assert.Single(table.Rows));
    }

    [Fact]
    public void Two_line_breaks_split_loose_text_into_paragraphs_and_one_does_not()
    {
        var blocks = _cleaner.ToBlocks("""
            <span class="description-body">First paragraph<br><br>Second <b>bold</b> line<br>continues here.<br/><br/>Third.</span>
            """);

        Assert.Equal(
            ["Paragraph: First paragraph", "Paragraph: Second bold line continues here.", "Paragraph: Third."],
            Describe(blocks));
    }

    [Fact]
    public void Whitespace_and_entities_are_normalized_and_empty_or_repeated_blocks_dropped()
    {
        var blocks = _cleaner.ToBlocks("""
            <h1>  Pipeline
                Syntax </h1>
            <h1>Pipeline Syntax</h1>
            <p>Version:&nbsp;2.462 &amp; up</p>
            <p>   </p>
            """);

        Assert.Equal(["Heading1: Pipeline Syntax", "Paragraph: Version: 2.462 & up"], Describe(blocks));
    }

    [Fact]
    public void The_same_html_always_gives_the_same_blocks_and_hash()
    {
        const string html = "<h1>Pipeline</h1><p>Fast.</p><dl><dt>Retries</dt><dd>2</dd></dl>";

        var first = new DocumentContent("Pipeline", null, new TestSiteFields(), _cleaner.ToBlocks(html));
        var second = new DocumentContent("Pipeline", null, new TestSiteFields(), _cleaner.ToBlocks(html));

        Assert.Equal(first.ComputeHash(), second.ComputeHash());
    }

    [Fact]
    public void A_missing_root_gives_no_blocks_and_the_input_is_not_changed()
    {
        Assert.Empty(_cleaner.ToBlocks("<p>Text</p>", "main"));
        Assert.Empty(_cleaner.ToBlocks("<main><script>x()</script></main>", "main"));
    }

    private static List<string> Describe(IEnumerable<Block> blocks) =>
    [
        .. blocks.Select(b => b switch
        {
            ContentBlock { Kind: ContentBlockKind.Heading } h => $"Heading{h.HeadingLevel}: {h.Text}",
            ContentBlock { Kind: ContentBlockKind.List } l => $"List({(l.ListOrdered == true ? "ordered" : "unordered")}): {string.Join(" | ", l.ListItems!)}",
            ContentBlock { Kind: ContentBlockKind.Code } c => $"Code({c.CodeLanguage}): {c.Text}",
            ContentBlock c => $"{c.Kind}: {c.Text}",
            TableBlock t => $"Table({t.Caption}): {t.Rows.Count} rows",
            _ => b.GetType().Name,
        }),
    ];
}
