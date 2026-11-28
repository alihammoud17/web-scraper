namespace Scraper.Domain.Content;

/// <summary>
/// The local TestSite has no site-specific fields. Its editable pages are versioned like any other document, which is how
/// the versioning demo runs end to end without a live site. Shared by every local test site (<c>testsite</c> and the
/// host aliases <c>testsite-…</c>, which serve the same container).
/// </summary>
public sealed record TestSiteFields : SiteFields
{
    public const string SiteKey = "testsite";

    public override string Site => SiteKey;

    public override IEnumerable<KeyValuePair<string, string?>> CanonicalFields() => [];

    /// <summary>True for <c>testsite</c> and its aliases (<c>testsite-bench</c>, <c>testsite-versions</c>).</summary>
    public static bool IsLocalTestSite(string siteId) =>
        siteId == SiteKey || siteId.StartsWith(SiteKey + "-", StringComparison.Ordinal);
}
