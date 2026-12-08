using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scraper.Application.Ai;
using Scraper.Domain.Ai;

namespace Scraper.Infrastructure.Ai.Tests;

/// <summary>Opt-in calls to the real models, through AddModels, so the wiring and the ledger row are checked end to end.</summary>
public class ModelSmokeTests
{
    private static (ServiceProvider Services, InMemoryModelCallLedger Ledger) Build(string chatProvider, string chatModel, string apiKey)
    {
        var settings = AiOptionsValidatorTests.ValidSettings();
        settings["Ai:Chat:Provider"] = chatProvider;
        settings["Ai:Chat:Model"] = chatModel;
        settings["Ai:Ollama:Url"] = OllamaFactAttribute.Url;
        settings["Ai:Anthropic:ApiKey"] = apiKey;
        var ledger = new InMemoryModelCallLedger();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IModelCallLedger>(ledger);
        services.AddModels(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        return (services.BuildServiceProvider(), ledger);
    }

    [OllamaFact]
    public async Task Ollama_embeds_with_768_dimensions_and_records_a_free_call()
    {
        var (services, ledger) = Build("ollama", "llama3.2", "");
        using var _ = services;
        var generator = services.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();

        var embeddings = await generator.GenerateAsync(["search_document: Jenkins pipelines run on agents."]);

        Assert.Equal(768, Assert.Single(embeddings).Vector.Length);
        var call = Assert.Single(ledger.Calls);
        Assert.Equal(ModelCallKind.Embed, call.Kind);
        Assert.Equal("nomic-embed-text", call.Model);
        Assert.Equal(0m, call.CostUsd);
        Assert.True(call.Succeeded);
    }

    [AnthropicFact]
    public async Task Claude_answers_and_records_a_paid_call()
    {
        var (services, ledger) = Build("anthropic", "claude-haiku-5-5", Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")!);
        using var _ = services;
        var chat = services.GetRequiredService<IChatClient>();

        var response = await chat.GetResponseAsync("Reply with the single word: ok", new ChatOptions { MaxOutputTokens = 16 });

        Assert.False(string.IsNullOrWhiteSpace(response.Text));
        var call = Assert.Single(ledger.Calls);
        Assert.Equal(ModelCallKind.Chat, call.Kind);
        Assert.True(call.InputTokens > 0);
        Assert.True(call.CostUsd > 0m);
    }
}
