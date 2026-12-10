namespace Scraper.Domain.Content;

/// <summary>How a chunk was cut (P16a): by the document's structure (the default), or as overlapping sentence windows (P19's comparison).</summary>
public enum ChunkerKind
{
    Structure,
    SentenceWindow,
}
