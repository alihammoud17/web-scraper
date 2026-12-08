using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Scraper.Application.Ai;

namespace Scraper.Infrastructure.Ai.Tests;

public class AddModelsTests
{
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IModelCallLedger, InMemoryModelCallLedger>();
        services.AddModels(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("anthropic", "claude-haiku-5-5")]
    [InlineData("ollama", "llama3.2")]
    public void Both_clients_resolve_wrapped_in_the_ledger(string provider, string model)
    {
        var settings = AiOptionsValidatorTests.ValidSettings();
        settings["Ai:Chat:Provider"] = provider;
        settings["Ai:Chat:Model"] = model;
        using var services = Build(settings);

        Assert.IsType<LedgerChatClient>(services.GetRequiredService<IChatClient>());
        Assert.IsType<LedgerEmbeddingGenerator>(services.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>());
    }

    [Fact]
    public void A_bad_setting_stops_resolution_with_the_variable_name()
    {
        var settings = AiOptionsValidatorTests.ValidSettings();
        settings["Ai:Chat:Provider"] = "openai";
        using var services = Build(settings);

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IChatClient>());
        Assert.Contains("Ai__Chat__Provider", error.Message);
    }
}
