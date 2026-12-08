using Scraper.Application.Ai;

namespace Scraper.Application.Tests;

public class ModelPricesTests
{
    [Fact]
    public void Haiku_costs_its_listed_price()
    {
        // 1M input at $0.10 + 200K output at $0.50 per million
        Assert.Equal(0.20m, ModelPrices.Cost("claude-haiku-5-5", 1_000_000, 200_000));
    }

    [Fact]
    public void A_free_model_costs_zero_even_without_token_counts()
    {
        Assert.Equal(0m, ModelPrices.Cost("nomic-embed-text", null, null));
    }

    [Fact]
    public void An_unknown_model_or_missing_counts_on_a_paid_model_give_no_cost()
    {
        Assert.Null(ModelPrices.Cost("gpt-unknown", 100, 100));
        Assert.Null(ModelPrices.Cost("claude-haiku-5-5", null, 100));
    }
}
