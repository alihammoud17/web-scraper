using Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Scraper.Application.Ai;

namespace Scraper.Infrastructure.Ai;

public static class ModelServiceCollectionExtensions
{
    /// <summary>
    /// The worker's model clients (ADR 0020): <see cref="IChatClient"/> on Anthropic or Ollama, and
    /// <see cref="IEmbeddingGenerator{TInput,TEmbedding}"/> on Ollama, each wrapped so every call is a <c>model_calls</c>
    /// row, and the <see cref="EmbeddingModel"/> (name and size) the index jobs use. Needs an <see cref="IModelCallLedger"/> (AddInfrastructure registers it). Bad settings stop the host at startup.
    /// </summary>
    public static IServiceCollection AddModels(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AiOptions>().Bind(configuration.GetSection(AiOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<AiOptions>, AiOptionsValidator>();
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<IChatClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AiOptions>>().Value;
            IChatClient inner = options.Chat.Provider == AiOptionsValidator.Anthropic
                ? new AnthropicClient { ApiKey = options.Anthropic.ApiKey }.AsIChatClient(options.Chat.Model)
                : new OllamaApiClient(new Uri(options.Ollama.Url), options.Chat.Model);
            return new LedgerChatClient(
                inner, provider.GetRequiredService<IModelCallLedger>(), options.Chat.Model, provider.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<AiOptions>>().Value;
            return new LedgerEmbeddingGenerator(
                new OllamaApiClient(new Uri(options.Ollama.Url), options.Embedding.Model),
                provider.GetRequiredService<IModelCallLedger>(), options.Embedding.Model, provider.GetRequiredService<TimeProvider>());
        });

        services.AddSingleton(provider =>
        {
            var embedding = provider.GetRequiredService<IOptions<AiOptions>>().Value.Embedding;
            return new EmbeddingModel(embedding.Model, embedding.Dimensions);
        });

        services.AddHostedService<ModelsStartupLog>();
        return services;
    }
}

/// <summary>One line at startup naming the models in use; never the key.</summary>
internal sealed class ModelsStartupLog(IOptions<AiOptions> options, ILogger<ModelsStartupLog> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var ai = options.Value;
        logger.LogInformation(
            "Models: chat {ChatProvider}/{ChatModel}; embeddings ollama/{EmbeddingModel} ({Dimensions}) at {OllamaUrl}",
            ai.Chat.Provider, ai.Chat.Model, ai.Embedding.Model, ai.Embedding.Dimensions, ai.Ollama.Url);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
