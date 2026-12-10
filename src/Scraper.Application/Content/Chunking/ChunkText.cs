using System.Text.RegularExpressions;

namespace Scraper.Application.Content.Chunking;

/// <summary>
/// The text rules both chunkers share (P16a): the size limits, the token estimate, the email mask, sentence splitting and
/// the embedding input. There is no tokenizer here, so tokens are estimated as characters / 4; the limits leave room for
/// that estimate to be off by 2× and still stay well under the 2K-token context Ollama serves nomic-embed-text with.
/// </summary>
public static partial class ChunkText
{
    /// <summary>A structure chunk below this (estimated) size takes in the next section if the result still fits.</summary>
    public const int MinTokens = 300;

    /// <summary>The largest chunk the chunkers cut, measured on the embedding input (prefix included).</summary>
    public const int MaxTokens = 500;

    /// <summary>The hard cap every chunk's embedding input stays under.</summary>
    public const int CapTokens = 512;

    public const string EmailMask = "[email]";

    private const int CharsPerToken = 4;
    private const int MaxPrefixChars = 512;
    private const string PathSeparator = " › ";

    public static int EstimateTokens(string text) => (text.Length + CharsPerToken - 1) / CharsPerToken;

    public const string MentionMask = "@user";

    /// <summary>Every email address becomes <see cref="EmailMask"/> (personal data, docs/compliance/sites.md gate point 5).</summary>
    public static string MaskEmails(string text) => Email().Replace(text, EmailMask);

    /// <summary>
    /// Emails masked, and every "@handle" mention of one of <paramref name="authorHandles"/> (a forum topic's post authors)
    /// becomes <see cref="MentionMask"/>: author handles live in chunk metadata, never in chunk text.
    /// </summary>
    public static string MaskPersonalData(string text, IReadOnlyCollection<string> authorHandles)
    {
        var masked = MaskEmails(text);
        foreach (var handle in authorHandles)
        {
            // Not part of a longer handle (@bob in @bob.smith), but a sentence's full stop may follow (@bob.).
            masked = Regex.Replace(masked, "@" + Regex.Escape(handle) + @"(?![\w-]|\.[\w-])", MentionMask, RegexOptions.CultureInvariant);
        }
        return masked;
    }

    /// <summary>"title › h1 › h2 …": the first heading is left out when it repeats the title (as jenkins.io's h1 does).</summary>
    public static string Prefix(string title, IReadOnlyList<string> headingPath)
    {
        var path = headingPath.Count > 0 && headingPath[0] == title ? headingPath.Skip(1) : headingPath;
        var prefix = MaskEmails(string.Join(PathSeparator, path.Prepend(title)));
        return prefix.Length <= MaxPrefixChars ? prefix : prefix[..(MaxPrefixChars - 1)] + "…";
    }

    /// <summary>Exactly what is embedded: the prefix, a blank line, the chunk text. The model's task prefix is P16b's.</summary>
    public static string EmbedText(string title, IReadOnlyList<string> headingPath, string text) => Prefix(title, headingPath) + "\n\n" + text;

    /// <summary>How many characters of chunk text fit under <see cref="MaxTokens"/> with this prefix.</summary>
    public static int BodyBudget(string title, IReadOnlyList<string> headingPath) =>
        (MaxTokens * CharsPerToken) - Prefix(title, headingPath).Length - 2;

    public static IReadOnlyList<string> Sentences(string text) =>
        [.. SentenceEnd().Split(text).Select(s => s.Trim()).Where(s => s.Length > 0)];

    /// <summary>Cuts <paramref name="text"/> into pieces of at most <paramref name="maxChars"/>, at whitespace where possible.</summary>
    public static IReadOnlyList<string> CutAtWhitespace(string text, int maxChars)
    {
        var pieces = new List<string>();
        var rest = text.Trim();
        while (rest.Length > maxChars)
        {
            var cut = rest.LastIndexOf(' ', maxChars);
            if (cut <= 0)
            {
                cut = maxChars;
            }
            pieces.Add(rest[..cut].TrimEnd());
            rest = rest[cut..].TrimStart();
        }
        if (rest.Length > 0)
        {
            pieces.Add(rest);
        }
        return pieces;
    }

    /// <summary>Groups items in order so that each group, joined with <paramref name="separator"/>, is at most <paramref name="maxChars"/>.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Pack(IEnumerable<string> items, string separator, int maxChars)
    {
        var groups = new List<IReadOnlyList<string>>();
        var current = new List<string>();
        var length = 0;
        foreach (var item in items)
        {
            if (current.Count > 0 && length + separator.Length + item.Length > maxChars)
            {
                groups.Add(current);
                current = [];
                length = 0;
            }
            length += (current.Count > 0 ? separator.Length : 0) + item.Length;
            current.Add(item);
        }
        if (current.Count > 0)
        {
            groups.Add(current);
        }
        return groups;
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    // A sentence ends at . ! or ? followed by whitespace and a capital, a digit, a quote or an opening bracket.
    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z0-9""'(\[])")]
    private static partial Regex SentenceEnd();
}
