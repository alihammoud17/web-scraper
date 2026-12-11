namespace Scraper.Contracts;

/// <summary>Body of <c>POST /ask</c>: a Jenkins or CI/CD question, and optionally the one site to answer from.</summary>
public sealed record AskRequest(string Question, string? Site = null);
