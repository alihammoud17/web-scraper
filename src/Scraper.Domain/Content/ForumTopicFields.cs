namespace Scraper.Domain.Content;

/// <summary>
/// Jenkins community forum (Discourse) topic facts. The author is stored as a handle only, as the attribution CC BY 3.0
/// requires (no profile data: docs/compliance/sites.md). Views, likes and reply counts are volatile and live in
/// <see cref="MetricsSnapshot"/>, outside the hash; a new reply still changes the content (a new post block).
/// </summary>
public sealed record ForumTopicFields(
    string? Category,
    IReadOnlyList<string> Tags,
    string? AuthorHandle,
    DateTimeOffset? CreatedAt,
    int? AcceptedAnswerPost) : SiteFields
{
    public const string SiteKey = "jenkins-community";

    public override string Site => SiteKey;

    public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields() =>
        ListFields("tags", Tags).Concat(
        [
            Field("category", Category),
            Field("author", AuthorHandle),
            Field("created_at", Format(CreatedAt)),
            Field("accepted_answer_post", Format((long?)AcceptedAnswerPost)),
        ]);
}
