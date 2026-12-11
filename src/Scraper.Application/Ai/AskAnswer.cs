namespace Scraper.Application.Ai;

/// <summary>
/// The result of an ask job (P18a): the checked answer text, its status and the reason for it, its citations, and the chat
/// model that wrote it (null when the distance gate refused without a model call).
/// </summary>
public sealed record AskAnswer(AskStatus Status, string Text, IReadOnlyList<AskCitationData> Citations, string? Model, string Reason);
