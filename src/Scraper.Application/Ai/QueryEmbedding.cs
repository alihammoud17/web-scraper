namespace Scraper.Application.Ai;

/// <summary>A search question's vector and the model that made it (the model names the cached chunk vectors to compare with).</summary>
public sealed record QueryEmbedding(string Model, float[] Vector);
