namespace Scraper.Application.Ai;

/// <summary>Prices in US dollars per million tokens, keyed by the configured model name.</summary>
public static class ModelPrices
{
    private sealed record Price(decimal InputPerMillion, decimal OutputPerMillion);

    private static readonly Dictionary<string, Price> Prices = new()
    {
        // Anthropic API, checked 2026-12-07 on the pricing page (ADR 0020). Haiku's higher tier for prompts over 100,000
        // tokens isn't modelled: prompts built from a few retrieved excerpts stay far below it.
        ["claude-haiku-5-5"] = new Price(0.10m, 0.50m),
        ["claude-sonnet-5-5"] = new Price(2m, 10m),

        // Ollama, run locally: free.
        ["nomic-embed-text"] = new Price(0m, 0m),
        ["llama3.2"] = new Price(0m, 0m),
        ["qwen3.5:4b-q4_K_M"] = new Price(0m, 0m), // P19's measured alternative to Haiku
    };

    /// <summary>
    /// The call's cost; null when the model isn't in the table, or when a paid model reported no token counts, so an
    /// unknown cost never shows up as $0. A free model costs 0 even without counts.
    /// </summary>
    public static decimal? Cost(string model, long? inputTokens, long? outputTokens)
    {
        if (!Prices.TryGetValue(model, out var price))
        {
            return null;
        }
        if (price is { InputPerMillion: 0m, OutputPerMillion: 0m })
        {
            return 0m;
        }
        if (inputTokens is null || outputTokens is null)
        {
            return null;
        }
        return (inputTokens.Value * price.InputPerMillion + outputTokens.Value * price.OutputPerMillion) / 1_000_000m;
    }
}
