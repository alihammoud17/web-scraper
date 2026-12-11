namespace Scraper.Application.Ai;

/// <summary>
/// One citation of an answer (P18a), built by the server from the excerpt it sent as <see cref="Number"/>: the URL, title
/// and licence come from the database, never from the model's text. <see cref="Snippet"/> is safe HTML.
/// </summary>
public sealed record AskCitationData(
    int Number,
    Guid ChunkId,
    Guid DocumentId,
    string SiteId,
    string Url,
    string Title,
    IReadOnlyList<string> HeadingPath,
    string Snippet,
    string Licence);
