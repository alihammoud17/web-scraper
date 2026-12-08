namespace Scraper.Infrastructure.Ai.Tests;

public class AiOptionsValidatorTests
{
    internal static Dictionary<string, string?> ValidSettings() => new()
    {
        ["Ai:Chat:Provider"] = "anthropic",
        ["Ai:Chat:Model"] = "claude-haiku-5-5",
        ["Ai:Embedding:Model"] = "nomic-embed-text",
        ["Ai:Embedding:Dimensions"] = "768",
        ["Ai:Ollama:Url"] = "http://ollama:11434",
        ["Ai:Anthropic:ApiKey"] = "test-key",
    };

    private static AiOptions Options(string? key = null, string? value = null)
    {
        var settings = ValidSettings();
        if (key is not null)
        {
            settings[key] = value;
        }
        return new AiOptions
        {
            Chat = { Provider = settings["Ai:Chat:Provider"] ?? "", Model = settings["Ai:Chat:Model"] ?? "" },
            Embedding = { Model = settings["Ai:Embedding:Model"] ?? "", Dimensions = int.Parse(settings["Ai:Embedding:Dimensions"] ?? "0") },
            Ollama = { Url = settings["Ai:Ollama:Url"] ?? "" },
            Anthropic = { ApiKey = settings["Ai:Anthropic:ApiKey"] ?? "" },
        };
    }

    [Fact]
    public void Valid_settings_pass()
    {
        Assert.True(new AiOptionsValidator().Validate(null, Options()).Succeeded);
    }

    [Theory]
    [InlineData("Ai:Chat:Provider", "openai", "Ai__Chat__Provider")]
    [InlineData("Ai:Chat:Provider", "", "Ai__Chat__Provider")]
    [InlineData("Ai:Chat:Model", "", "Ai__Chat__Model")]
    [InlineData("Ai:Embedding:Model", " ", "Ai__Embedding__Model")]
    [InlineData("Ai:Embedding:Dimensions", "0", "Ai__Embedding__Dimensions")]
    [InlineData("Ai:Ollama:Url", "ollama:11434", "Ai__Ollama__Url")]
    [InlineData("Ai:Ollama:Url", "ftp://ollama", "Ai__Ollama__Url")]
    [InlineData("Ai:Anthropic:ApiKey", "", "Ai__Anthropic__ApiKey")]
    public void A_bad_setting_fails_and_names_the_variable(string key, string value, string variable)
    {
        var result = new AiOptionsValidator().Validate(null, Options(key, value));

        Assert.True(result.Failed);
        var failure = Assert.Single(result.Failures!);
        Assert.Contains(variable, failure);
    }

    [Fact]
    public void The_anthropic_key_is_not_needed_for_ollama()
    {
        var options = Options("Ai:Anthropic:ApiKey", "");
        options.Chat.Provider = "ollama";
        options.Chat.Model = "llama3.2";

        Assert.True(new AiOptionsValidator().Validate(null, options).Succeeded);
    }
}
