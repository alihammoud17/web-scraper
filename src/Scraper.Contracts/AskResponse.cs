namespace Scraper.Contracts;

/// <summary>
/// The answer of <c>POST /ask</c>. <see cref="Status"/> is "grounded" (every sentence cites an excerpt that was sent),
/// "unverified" (a sentence cites nothing, or a citation number that wasn't sent was removed) or "refused" (the sources
/// don't cover the question, or it isn't a Jenkins or CI/CD question: no citations, and <see cref="Answer"/> is the model's
/// one-sentence refusal, or empty when the server refused without asking a model). <see cref="Reason"/> explains the
/// status; <see cref="Model"/> is the chat model that wrote the answer, null when no model was asked.
/// </summary>
public sealed record AskResponse(string Status, string Answer, IReadOnlyList<AskCitation> Citations, string? Model, string Reason);
