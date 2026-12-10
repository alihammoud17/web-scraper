using System.Globalization;
using System.Text.RegularExpressions;

namespace Scraper.Domain.Content;

/// <summary>
/// Jenkins community forum (Discourse) topic facts. The author is stored as a handle only, as the attribution CC BY 3.0
/// requires (no profile data: docs/compliance/sites.md). Views, likes and reply counts are volatile and live in
/// <see cref="MetricsSnapshot"/>, outside the hash; a new reply still changes the content (a new post block).
/// </summary>
public sealed partial record ForumTopicFields(
    string? Category,
    IReadOnlyList<string> Tags,
    string? AuthorHandle,
    DateTimeOffset? CreatedAt,
    int? AcceptedAnswerPost) : SiteFields
{
    public const string SiteKey = "jenkins-community";

    private const string UnknownHandle = "unknown";

    public override string Site => SiteKey;

    public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields() =>
        ListFields("tags", Tags).Concat(
        [
            Field("category", Category),
            Field("author", AuthorHandle),
            Field("created_at", Format(CreatedAt)),
            Field("accepted_answer_post", Format((long?)AcceptedAnswerPost)),
        ]);

    /// <summary>
    /// The heading each post becomes, "#N · handle · date" (plus " · accepted answer"), so attribution stays next to the
    /// post text. Read back by <see cref="TryReadPostHeading"/>, which keeps the handle out of chunk text (P16a).
    /// </summary>
    public static string PostHeading(int number, string? handle, DateTimeOffset? date, bool accepted) =>
        string.Create(CultureInfo.InvariantCulture,
            $"#{number} · {handle ?? UnknownHandle} · {date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "undated"}{(accepted ? " · accepted answer" : "")}");

    /// <summary>
    /// Splits a <see cref="PostHeading"/> into the heading without the handle ("#N · date[ · accepted answer]") and the
    /// handle (null when it was unknown). False for any other heading.
    /// </summary>
    public static bool TryReadPostHeading(string heading, out string withoutHandle, out string? handle)
    {
        var match = PostHeadingPattern().Match(heading ?? string.Empty);
        if (!match.Success)
        {
            withoutHandle = heading ?? string.Empty;
            handle = null;
            return false;
        }
        withoutHandle = $"#{match.Groups["number"].Value} · {match.Groups["date"].Value}{match.Groups["accepted"].Value}";
        handle = match.Groups["handle"].Value is var value && value != UnknownHandle ? value : null;
        return true;
    }

    [GeneratedRegex(@"^#(?<number>\d+) · (?<handle>.+?) · (?<date>\d{4}-\d{2}-\d{2}|undated)(?<accepted> · accepted answer)?$")]
    private static partial Regex PostHeadingPattern();
}
