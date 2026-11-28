namespace Scraper.Domain.Content;

public enum DocumentKind
{
    /// <summary>A GTA BOOM vehicle page.</summary>
    Vehicle,

    /// <summary>A Rockstar Newswire article.</summary>
    NewsArticle,

    /// <summary>A GTA5-Mods.com mod detail page.</summary>
    Mod,

    /// <summary>A plain local test page (TestSite <c>/editable/{id}</c>), used to demonstrate versioning.</summary>
    Page,
}
