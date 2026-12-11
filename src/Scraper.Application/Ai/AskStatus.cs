namespace Scraper.Application.Ai;

/// <summary>
/// What the server's citation check says about an answer (P18a): where its words came from, not whether they are right.
/// </summary>
public enum AskStatus
{
    /// <summary>Every sentence cites an excerpt that was sent, and no citation had to be removed.</summary>
    Grounded,

    /// <summary>An answer, but a sentence cites nothing, nothing is cited, or a number that wasn't sent was removed.</summary>
    Unverified,

    /// <summary>No answer: the closest excerpt was too far (no model call), or the model said the sources don't cover it.</summary>
    Refused,
}
