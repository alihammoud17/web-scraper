namespace Scraper.Domain.Content;

/// <summary>
/// The local TestSite has no site-specific fields. Its editable pages are versioned like any other document, which is how
/// the versioning demo runs end to end without a live site.
/// </summary>
public sealed record TestSiteFields : SiteFields
{
    public const string SiteKey = "testsite";

    public override string Site => SiteKey;

    public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields() => [];
}
