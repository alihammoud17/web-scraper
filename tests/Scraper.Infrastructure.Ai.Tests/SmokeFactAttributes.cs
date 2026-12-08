namespace Scraper.Infrastructure.Ai.Tests;

/// <summary>
/// A test against the compose Ollama (published on <c>localhost:11435</c>, with <c>nomic-embed-text</c> pulled). Runs when
/// <c>SCRAPER_TEST_OLLAMA=1</c>; skipped otherwise, and in CI (no model download there).
/// </summary>
public sealed class OllamaFactAttribute : FactAttribute
{
    public const string Url = "http://localhost:11435";

    public OllamaFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SCRAPER_TEST_OLLAMA") != "1")
        {
            Skip = "Set SCRAPER_TEST_OLLAMA=1 (with the compose ollama service running) to run the Ollama smoke test.";
        }
    }
}

/// <summary>
/// A test that makes one real, paid Claude Haiku call (well under $0.0001). Runs when <c>SCRAPER_TEST_ANTHROPIC=1</c> and
/// <c>ANTHROPIC_API_KEY</c> is set; skipped otherwise, and in CI (no key there).
/// </summary>
public sealed class AnthropicFactAttribute : FactAttribute
{
    public AnthropicFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SCRAPER_TEST_ANTHROPIC") != "1"
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
        {
            Skip = "Set SCRAPER_TEST_ANTHROPIC=1 and ANTHROPIC_API_KEY to run the Anthropic smoke test (one paid call).";
        }
    }
}
