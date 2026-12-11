using System.Globalization;
using System.Text.RegularExpressions;
using Scraper.Application.Search;

namespace Scraper.Application.Ai;

/// <summary>
/// The server's check of an answer's citations (P18a; adapted from ai-labs). The citations are built only from the
/// excerpts the server sent (number n is <c>excerpts[n - 1]</c>), so their URL, title and licence come from the
/// database, never from the model's text. A number that wasn't sent is removed from the answer.
/// <list type="bullet">
/// <item><see cref="AskStatus.Refused"/>: the model set <c>notInSources</c>; any citations are dropped.</item>
/// <item><see cref="AskStatus.Grounded"/>: no number was removed and every sentence cites an excerpt.</item>
/// <item><see cref="AskStatus.Unverified"/>: anything else (nothing cited, a number removed, a sentence without one).</item>
/// </list>
/// A "sentence" is a piece of the answer ending in <c>. ! ?</c> (not when a citation follows) or a line break, with
/// fenced code blocks left out and inline code counted as one word. A piece without letters or digits, or ending in a colon (the lead-in of a list), needs no
/// citation. The rule is mechanical on purpose: anyone can check it; whether the cited excerpt says it is P19's question.
/// </summary>
public static partial class CitationCheck
{
    public static AskAnswer Evaluate(string answer, bool notInSources, IReadOnlyList<RetrievedChunk> excerpts, string? model)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(excerpts);
        if (notInSources)
        {
            return new AskAnswer(AskStatus.Refused, answer.Trim(), [], model,
                "The model said the sources don't cover the question, or that it isn't a Jenkins or CI/CD question.");
        }

        var cited = new SortedSet<int>();
        var removed = new SortedSet<int>();
        var text = Citation().Replace(answer, m =>
        {
            var numbers = m.Groups["numbers"].Value.Split(',').Select(n => int.Parse(n.Trim(), CultureInfo.InvariantCulture)).ToList();
            var kept = numbers.Where(n => n >= 1 && n <= excerpts.Count).ToList();
            cited.UnionWith(kept);
            removed.UnionWith(numbers.Except(kept));
            if (kept.Count == numbers.Count)
            {
                return m.Value;
            }
            return kept.Count == 0 ? string.Empty : $"{m.Groups["space"].Value}[{string.Join(", ", kept)}]";
        }).Trim();

        var problems = new List<string>();
        if (removed.Count > 0)
        {
            problems.Add($"{Numbers(removed)} {(removed.Count == 1 ? "wasn't" : "weren't")} among the {excerpts.Count} excerpts sent and {(removed.Count == 1 ? "was" : "were")} removed");
        }
        if (cited.Count == 0)
        {
            problems.Add("the answer cites no excerpt");
        }
        else if (Sentences(text).Count(s => !Citation().IsMatch(s)) is var uncited and > 0)
        {
            problems.Add($"{uncited} {(uncited == 1 ? "sentence cites" : "sentences cite")} no excerpt");
        }

        var citations = cited.Select(n => Cite(n, excerpts[n - 1])).ToList();
        if (problems.Count == 0)
        {
            return new AskAnswer(AskStatus.Grounded, text, citations, model,
                $"Every sentence cites one of the {excerpts.Count} excerpts sent ({Numbers(cited)}).");
        }
        var reason = string.Join("; ", problems);
        return new AskAnswer(AskStatus.Unverified, text, citations, model, $"{char.ToUpperInvariant(reason[0])}{reason[1..]}.");
    }

    private static IEnumerable<string> Sentences(string text) =>
        SentenceBreak().Split(InlineCode().Replace(CodeBlock().Replace(text, "\n"), "code"))
            .Select(s => s.Trim())
            .Where(s => s.Any(char.IsLetterOrDigit) && !s.EndsWith(':'));

    private static AskCitationData Cite(int number, RetrievedChunk c) => new(
        number, c.ChunkId, c.DocumentId, c.SiteId, c.Url, c.Title, c.HeadingPath, Snippets.ToHtml(c.Snippet),
        c.Licence ?? throw new InvalidOperationException($"Chunk {c.ChunkId} has no licence and must not be cited."));

    private static string Numbers(IEnumerable<int> numbers) => string.Concat(numbers.Select(n => $"[{n}]"));

    /// <summary>[2], [1][3] and [1, 3]: one or two digits, so a year such as [2024] isn't a citation.</summary>
    [GeneratedRegex(@"(?<space>[ \t]?)\[(?<numbers>\d{1,2}(?:\s*,\s*\d{1,2})*)\]", RegexOptions.CultureInvariant)]
    private static partial Regex Citation();

    [GeneratedRegex(@"(?<=[.!?])\s+(?!\[)|\n+", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBreak();

    [GeneratedRegex(@"```.*?```", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex CodeBlock();

    /// <summary>Inline code (<c>`{ ... }`</c>, <c>`e.g. this`</c>) is one word, so a full stop inside it ends no sentence.</summary>
    [GeneratedRegex(@"`[^`\n]*`", RegexOptions.CultureInvariant)]
    private static partial Regex InlineCode();
}
