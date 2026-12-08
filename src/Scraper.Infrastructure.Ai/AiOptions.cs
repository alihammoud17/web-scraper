using Microsoft.Extensions.Options;

namespace Scraper.Infrastructure.Ai;

/// <summary>The model settings (ADR 0020), from <c>Ai__*</c> environment variables. Checked at startup by <see cref="AiOptionsValidator"/>.</summary>
public sealed class AiOptions
{
    public const string Section = "Ai";

    public ChatSettings Chat { get; set; } = new();

    public EmbeddingSettings Embedding { get; set; } = new();

    public OllamaSettings Ollama { get; set; } = new();

    public AnthropicSettings Anthropic { get; set; } = new();

    public sealed class ChatSettings
    {
        /// <summary><c>anthropic</c> (the answers' model) or <c>ollama</c> (the free development fallback).</summary>
        public string Provider { get; set; } = string.Empty;

        public string Model { get; set; } = string.Empty;
    }

    /// <summary>Always on Ollama: Anthropic has no embeddings API.</summary>
    public sealed class EmbeddingSettings
    {
        public string Model { get; set; } = string.Empty;

        /// <summary>The vector size; must match the vector column (768 for <c>nomic-embed-text</c>, ADR 0021).</summary>
        public int Dimensions { get; set; }
    }

    public sealed class OllamaSettings
    {
        public string Url { get; set; } = string.Empty;
    }

    public sealed class AnthropicSettings
    {
        public string ApiKey { get; set; } = string.Empty;
    }
}

/// <summary>Stops the worker at startup on a bad model setting, with a message that names the environment variable.</summary>
public sealed class AiOptionsValidator : IValidateOptions<AiOptions>
{
    public const string Anthropic = "anthropic";
    public const string Ollama = "ollama";

    public ValidateOptionsResult Validate(string? name, AiOptions options)
    {
        var errors = Errors(options).ToList();
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static IEnumerable<string> Errors(AiOptions options)
    {
        if (options.Chat.Provider is not (Anthropic or Ollama))
        {
            yield return $"Ai__Chat__Provider must be \"{Anthropic}\" or \"{Ollama}\", but is \"{options.Chat.Provider}\".";
        }
        if (string.IsNullOrWhiteSpace(options.Chat.Model))
        {
            yield return "Ai__Chat__Model is not set (for example claude-haiku-5-5, or llama3.2 on Ollama).";
        }
        if (string.IsNullOrWhiteSpace(options.Embedding.Model))
        {
            yield return "Ai__Embedding__Model is not set (for example nomic-embed-text).";
        }
        if (options.Embedding.Dimensions <= 0)
        {
            yield return $"Ai__Embedding__Dimensions must be greater than 0, but is {options.Embedding.Dimensions}.";
        }
        if (!Uri.TryCreate(options.Ollama.Url, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
        {
            yield return $"Ai__Ollama__Url must be an absolute http(s) URL, but is \"{options.Ollama.Url}\".";
        }
        if (options.Chat.Provider == Anthropic && string.IsNullOrWhiteSpace(options.Anthropic.ApiKey))
        {
            yield return "Ai__Anthropic__ApiKey is not set, and Ai__Chat__Provider is \"anthropic\".";
        }
    }
}
