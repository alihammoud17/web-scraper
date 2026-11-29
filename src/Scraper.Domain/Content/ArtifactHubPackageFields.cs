namespace Scraper.Domain.Content;

/// <summary>
/// Artifact Hub package facts (Tekton tasks and pipelines, Argo templates). Package READMEs and metadata belong to their
/// publishers, who are credited. Stars are volatile and live in <see cref="MetricsSnapshot"/>. Extracted from the rendered
/// page (P9).
/// </summary>
public sealed record ArtifactHubPackageFields(
    string? Kind,
    string? Repository,
    string? Version,
    string? Publisher,
    string? License) : SiteFields
{
    public const string SiteKey = "artifacthub";

    public override string Site => SiteKey;

    public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields() =>
    [
        Field("kind", Kind),
        Field("repository", Repository),
        Field("version", Version),
        Field("publisher", Publisher),
        Field("license", License),
    ];
}
