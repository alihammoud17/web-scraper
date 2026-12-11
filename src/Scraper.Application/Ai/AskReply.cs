namespace Scraper.Application.Ai;

/// <summary>A worker's reply to an <see cref="AskJob"/>: the answer, or the error that stopped it.</summary>
public sealed record AskReply(AskAnswer? Answer, string? Error);
