namespace Scraper.Contracts;

/// <summary>
/// A source of a <c>POST /ask</c> answer, cited in the text as [<see cref="Number"/>]. The URL, title and licence come from
/// the database, never from the model; <see cref="Snippet"/> is safe HTML (the matched words in <c>&lt;mark&gt;</c>).
/// </summary>
public sealed record AskCitation(
    int Number,
    Guid DocumentId,
    string SiteId,
    string Url,
    string Title,
    IReadOnlyList<string> HeadingPath,
    string Snippet,
    string Licence);
