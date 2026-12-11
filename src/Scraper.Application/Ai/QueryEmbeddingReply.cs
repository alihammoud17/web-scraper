namespace Scraper.Application.Ai;

/// <summary>
/// A worker's reply to a <see cref="QueryEmbeddingJob"/>: the model and the question's vector, or the error that stopped
/// it (then the API answers without the vector at once, instead of waiting out the timeout).
/// </summary>
public sealed record QueryEmbeddingReply(string? Model, float[]? Vector, string? Error);
