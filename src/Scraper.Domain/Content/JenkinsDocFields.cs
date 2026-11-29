namespace Scraper.Domain.Content;

/// <summary>
/// jenkins.io page facts: the docs section (<c>book</c>, <c>pipeline</c>, …), the kind of page, the plugins it links to
/// (ids from <c>plugins.jenkins.io/&lt;id&gt;</c> links) and a blog post's authors (credited, CC BY-SA 4.0). A blog post's
/// date is the shared <c>PublishedAt</c> column.
/// </summary>
public sealed record JenkinsDocFields(
    string? Section,
    JenkinsPageKind PageKind,
    IReadOnlyList<string> Plugins,
    IReadOnlyList<string> Authors) : SiteFields
{
    public const string SiteKey = "jenkins-io";

    public override string Site => SiteKey;

    public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields() =>
        ListFields("plugins", Plugins).Concat(ListFields("authors", Authors)).Concat(
        [
            Field("section", Section),
            Field("page_kind", PageKind.ToString()),
        ]);
}

/// <summary>What a jenkins.io page is.</summary>
public enum JenkinsPageKind
{
    Documentation,
    StepsReference,
    BlogPost,
}
