namespace Scraper.Application.Ai;

/// <summary>
/// The body of a message on the index queue: embed the chunks of one document version. <see cref="Attempt"/> is 1 for the
/// first try and grows with every delayed retry, as for crawl tasks (ADR 0012).
/// </summary>
public sealed record IndexJobMessage(Guid DocumentVersionId, int Attempt)
{
    public IndexJobMessage NextAttempt() => this with { Attempt = Attempt + 1 };
}
