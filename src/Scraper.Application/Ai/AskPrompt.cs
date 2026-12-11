using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using Scraper.Application.Search;

namespace Scraper.Application.Ai;

/// <summary>
/// The messages of an <c>/ask</c> call (P18a): the system prompt <c>prompts/ask-v1.md</c> (compiled in), then one user
/// message with the excerpts numbered from 1 and the question. Scraped text and the question are untrusted: each is
/// wrapped in its own delimiter (<c>&lt;excerpt …&gt;</c>, <c>&lt;question&gt;</c>), and any delimiter tag inside them
/// is escaped, so an excerpt can't close its own excerpt or open a question. Attribute values are HTML-encoded.
/// </summary>
public static partial class AskPrompt
{
    public const string Version = "ask-v1";

    public static string Instructions { get; } = Load();

    public static IReadOnlyList<ChatMessage> Build(string question, IReadOnlyList<RetrievedChunk> excerpts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(excerpts);
        var text = new StringBuilder();
        for (var i = 0; i < excerpts.Count; i++)
        {
            var c = excerpts[i];
            text.Append(CultureInfo.InvariantCulture,
                $"<excerpt n=\"{i + 1}\" site=\"{Attribute(c.SiteId)}\" title=\"{Attribute(c.Title)}\" section=\"{Attribute(string.Join(" > ", c.HeadingPath))}\" licence=\"{Attribute(c.Licence)}\">\n");
            text.Append(Escape(c.Text)).Append("\n</excerpt>\n\n");
        }
        text.Append("<question>").Append(Escape(question)).Append("</question>");
        return [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, text.ToString())];
    }

    /// <summary>Turns the <c>&lt;</c> of any excerpt or question tag (opening or closing, any case) into <c>&amp;lt;</c>.</summary>
    public static string Escape(string text) => Delimiter().Replace(text, m => "&lt;" + m.Value[1..]);

    private static string Attribute(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"{Version}.md")
            ?? throw new InvalidOperationException($"The embedded prompt {Version}.md is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"</?\s*(excerpt|question)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Delimiter();
}
