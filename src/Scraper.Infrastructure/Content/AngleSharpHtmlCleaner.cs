using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Scraper.Application.Content;
using Scraper.Domain.Content;

namespace Scraper.Infrastructure.Content;

/// <summary>
/// HTML → ordered blocks with AngleSharp (ADR 0013). First removes what isn't content (scripts, styles, navigation,
/// headers, footers, forms and buttons, images and media, hidden and screen-reader-only text, and anything whose id or
/// class names a cookie banner, ad, share widget or comment section), then walks the content root in document order:
/// <list type="bullet">
/// <item>h1–h6 → heading; p → paragraph; ul/ol → list (nested lists flattened in order); pre → code;</item>
/// <item>table → table block (th row = header, colspan repeats the cell); dl → table block with header Spec/Value;</item>
/// <item>loose text inside div/span/section → paragraphs, split where the HTML has two line breaks (br br).</item>
/// </list>
/// Text is whitespace-collapsed and entity-decoded; empty blocks and exact consecutive duplicates are dropped. The input is
/// never changed (the root is cloned), and the same HTML always gives the same blocks.
/// </summary>
public sealed partial class AngleSharpHtmlCleaner : IHtmlCleaner
{
    private const char LineBreak = '\u2028'; // stands for <br> inside the text buffer; source newlines are just whitespace

    private static readonly HtmlParser Parser = new();

    private static readonly string NoiseSelector = string.Join(", ",
        "script", "style", "noscript", "template", "svg", "iframe", "object", "embed", "canvas",
        "img", "picture", "figure", "video", "audio", "source",
        "nav", "header", "footer", "aside", "form", "button", "input", "select", "textarea", "dialog",
        "[role=navigation]", "[role=banner]", "[role=contentinfo]", "[role=complementary]", "[role=dialog]", "[role=tooltip]",
        "[aria-hidden=true]", "[hidden]", ".sr-only");

    /// <summary>Whole words in an id or class (split on spaces, '-' and '_') that mark non-content.</summary>
    private static readonly HashSet<string> NoiseWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "cookie", "cookies", "consent", "gdpr", "advert", "advertisement", "ads", "ad", "sponsor", "sponsored", "promo",
        "newsletter", "share", "sharing", "social", "comment", "comments", "reply", "replies", "qa", "disqus",
    };

    private static readonly HashSet<string> Inline = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "abbr", "b", "bdi", "bdo", "cite", "code", "data", "dfn", "em", "i", "kbd", "label", "mark", "q", "s", "samp",
        "small", "span", "strong", "sub", "sup", "time", "u", "var", "wbr", "font",
    };

    private const string BlockDescendants = "h1, h2, h3, h4, h5, h6, p, ul, ol, pre, table, dl, div, section, article, blockquote";

    private const string StructuredItems = "li dl, li table, li h1, li h2, li h3, li h4, li h5, li h6, li p, li pre";

    public IReadOnlyList<Block> ToBlocks(string html, string? rootSelector = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        using var document = Parser.ParseDocument(html);
        var root = rootSelector is null ? document.Body : document.QuerySelector(rootSelector);
        return root is null ? [] : ToBlocks(root);
    }

    /// <summary>The blocks of an element of an already parsed document (extractors use this after reading their fields).</summary>
    public IReadOnlyList<Block> ToBlocks(IElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var copy = (IElement)root.Clone(deep: true);
        RemoveNoise(copy);

        var walker = new Walker();
        walker.Walk(copy);
        walker.Flush();
        return walker.Blocks;
    }

    /// <summary>Whitespace collapsed to single spaces and trimmed (entities are already decoded by the parser).</summary>
    public static string Clean(string? text) => text is null ? string.Empty : Whitespace().Replace(text, " ").Trim();

    /// <summary>
    /// An element's text with a space wherever a block element or line break separates words (<c>TextContent</c> would
    /// glue "Step 1" and "Install the plugin" into "Step 1Install the plugin"), whitespace-collapsed.
    /// </summary>
    public static string TextOf(INode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var text = new StringBuilder();
        AppendText(node, text);
        return Clean(text.ToString());
    }

    private static void AppendText(INode node, StringBuilder text)
    {
        foreach (var child in node.ChildNodes)
        {
            switch (child)
            {
                case IText t:
                    text.Append(t.Data);
                    break;
                case IElement { LocalName: "br" }:
                    text.Append(' ');
                    break;
                case IElement e when Inline.Contains(e.LocalName):
                    AppendText(e, text);
                    break;
                case IElement e:
                    text.Append(' ');
                    AppendText(e, text);
                    text.Append(' ');
                    break;
                default:
                    break;
            }
        }
    }

    private static void RemoveNoise(IElement root)
    {
        foreach (var element in root.QuerySelectorAll(NoiseSelector).ToList())
        {
            element.Remove();
        }
        foreach (var element in root.QuerySelectorAll("[id], [class]").Where(IsNoise).ToList())
        {
            element.Remove();
        }
    }

    private static bool IsNoise(IElement element) =>
        Words(element.Id).Concat(element.ClassList.SelectMany(Words)).Any(NoiseWords.Contains);

    private static IEnumerable<string> Words(string? value) =>
        value is null ? [] : value.Split([' ', '-', '_'], StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("\u2028(?:\\s*\u2028)+")]
    private static partial Regex ParagraphBreak();

    private sealed class Walker
    {
        private readonly StringBuilder _text = new();

        private string? _lastHeading;

        public List<Block> Blocks { get; } = [];

        public void Walk(INode parent)
        {
            foreach (var node in parent.ChildNodes)
            {
                switch (node)
                {
                    case IText text:
                        _text.Append(text.Data);
                        break;
                    case IElement element:
                        Visit(element);
                        break;
                    default:
                        break; // comments and processing instructions carry no content
                }
            }
        }

        public void Flush()
        {
            var raw = _text.ToString();
            _text.Clear();
            foreach (var part in ParagraphBreak().Split(raw))
            {
                var paragraph = Clean(part.Replace(LineBreak, ' '));
                if (paragraph.Length > 0)
                {
                    Add(ContentBlock.Paragraph(paragraph));
                }
            }
        }

        private void Visit(IElement element)
        {
            var tag = element.LocalName;
            switch (tag)
            {
                case "br":
                    _text.Append(LineBreak);
                    return;
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    Flush();
                    var heading = TextOf(element);
                    if (heading.Length > 0)
                    {
                        _lastHeading = heading;
                        Add(ContentBlock.Heading(heading, tag[1] - '0'));
                    }
                    return;
                case "p":
                    Flush();
                    Walk(element); // keeps <br><br> paragraph breaks inside a <p>
                    Flush();
                    return;
                case "ul" or "ol" when element.QuerySelector(StructuredItems) is not null:
                    // Items holding spec lists, tables, headings or paragraphs are sections, not list entries.
                    Flush();
                    Walk(element);
                    Flush();
                    return;
                case "ul" or "ol":
                    Flush();
                    var items = ListItems(element).ToList();
                    if (items.Count > 0)
                    {
                        Add(ContentBlock.List(items, ordered: tag == "ol"));
                    }
                    return;
                case "pre":
                    Flush();
                    var code = element.TextContent.Trim();
                    if (code.Length > 0)
                    {
                        var language = element.QuerySelector("code[class*=language-]")?.ClassList
                            .FirstOrDefault(c => c.StartsWith("language-", StringComparison.Ordinal))?["language-".Length..];
                        Add(ContentBlock.Code(code, language));
                    }
                    return;
                case "table":
                    Flush();
                    AddTable(element);
                    return;
                case "dl":
                    Flush();
                    AddDefinitionList(element);
                    return;
                default:
                    if (Inline.Contains(tag) && element.QuerySelector(BlockDescendants) is null)
                    {
                        Walk(element); // inline text stays in the current paragraph
                    }
                    else
                    {
                        Flush();
                        Walk(element);
                        Flush();
                    }
                    return;
            }
        }

        private void Add(Block block)
        {
            if (Blocks.Count > 0 && SameContent(Blocks[^1], block))
            {
                return; // e.g. a heading repeated by a responsive layout
            }
            Blocks.Add(block);
        }

        private static bool SameContent(Block a, Block b) => (a, b) switch
        {
            (ContentBlock x, ContentBlock y) => x.Kind == y.Kind && x.Text == y.Text && x.HeadingLevel == y.HeadingLevel
                && (x.ListItems ?? []).SequenceEqual(y.ListItems ?? []),
            (TableBlock x, TableBlock y) => x.Caption == y.Caption && x.Header.SequenceEqual(y.Header)
                && x.Rows.Count == y.Rows.Count && x.Rows.Zip(y.Rows).All(r => r.First.SequenceEqual(r.Second)),
            _ => false,
        };

        private static IEnumerable<string> ListItems(IElement list)
        {
            foreach (var item in list.Children.Where(c => c.LocalName == "li"))
            {
                var nested = item.Children.Where(c => c.LocalName is "ul" or "ol").ToList();
                var own = (IElement)item.Clone(deep: true);
                foreach (var sublist in own.Children.Where(c => c.LocalName is "ul" or "ol").ToList())
                {
                    sublist.Remove();
                }
                var text = TextOf(own);
                if (text.Length > 0)
                {
                    yield return text;
                }
                foreach (var sub in nested.SelectMany(ListItems))
                {
                    yield return sub;
                }
            }
        }

        private void AddTable(IElement table)
        {
            var caption = table.QuerySelector("caption") is { } c ? TextOf(c) : string.Empty;
            var rows = table.QuerySelectorAll("tr").Where(r => r.Closest("table") == table).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            IReadOnlyList<string> header = [];
            var headerRow = rows.FirstOrDefault(r => r.ParentElement?.LocalName == "thead")
                ?? (rows[0].Children.All(c => c.LocalName == "th") ? rows[0] : null);
            if (headerRow is not null)
            {
                header = Cells(headerRow);
                rows.Remove(headerRow);
            }

            var body = rows.Select(Cells).Where(r => r.Any(c => c.Length > 0)).ToList();
            if (header.Count > 0 || body.Count > 0)
            {
                Add(new TableBlock(caption.Length > 0 ? caption : null, header, body));
            }
        }

        private static IReadOnlyList<string> Cells(IElement row) =>
            [.. row.Children.Where(c => c.LocalName is "td" or "th")
                .SelectMany(c => Enumerable.Repeat(TextOf(c), Math.Max(1, int.TryParse(c.GetAttribute("colspan"), out var span) ? span : 1)))];

        /// <summary>Each dt with the dd(s) after it becomes a row; the caption is the label just before the list.</summary>
        private void AddDefinitionList(IElement list)
        {
            var rows = new List<IReadOnlyList<string>>();
            string? term = null;
            foreach (var element in list.QuerySelectorAll("dt, dd").Where(e => e.Closest("dl") == list))
            {
                var text = TextOf(element);
                if (element.LocalName == "dt")
                {
                    term = text;
                }
                else if (term is not null)
                {
                    rows.Add([term, text]);
                    term = null;
                }
            }
            if (rows.Count > 0)
            {
                Add(new TableBlock(Caption(list), ["Spec", "Value"], rows));
            }
        }

        /// <summary>
        /// The nearest short label before the list (a heading, summary, legend or label, or a p/span/div of at most 80
        /// characters that isn't a sentence ending in "."), otherwise the last heading: "Tested Performance", "Advanced Stats".
        /// </summary>
        private string? Caption(IElement list)
        {
            for (var previous = list.PreviousElementSibling; previous is not null; previous = previous.PreviousElementSibling)
            {
                if (previous.LocalName is not ("p" or "span" or "div" or "summary" or "legend" or "label" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6"))
                {
                    break;
                }
                var label = TextOf(previous);
                if (label.Length is > 0 and <= 80 && !label.EndsWith('.'))
                {
                    return label;
                }
            }
            return _lastHeading;
        }
    }
}
