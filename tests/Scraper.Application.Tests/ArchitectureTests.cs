using System.Reflection;
using NetArchTest.Rules;

namespace Scraper.Application.Tests;

/// <summary>Enforces the dependency rule: Domain ← Application ← Infrastructure / hosts.</summary>
public class ArchitectureTests
{
    private static readonly string[] InfrastructureNamespaces =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "StackExchange.Redis",
        "RabbitMQ",
        "Microsoft.Playwright",
        "AngleSharp",
        "Microsoft.AspNetCore",
        "Anthropic",
        "OllamaSharp",
    ];

    // Assemblies that must never carry a model client or the API key (ADR 0020): only the Worker may.
    private static readonly string[] AssembliesWithoutModels =
        ["Scraper.Api", "Scraper.Autoscaler", "Scraper.Infrastructure", "Scraper.Infrastructure.Browser"];

    [Theory]
    [InlineData("Scraper.Domain")]
    [InlineData("Scraper.Application")]
    public void Core_does_not_depend_on_infrastructure(string assemblyName)
    {
        var result = Types.InAssembly(Assembly.Load(assemblyName))
            .ShouldNot().HaveDependencyOnAny(InfrastructureNamespaces)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Domain_does_not_depend_on_application()
    {
        var result = Types.InAssembly(Assembly.Load("Scraper.Domain"))
            .ShouldNot().HaveDependencyOn("Scraper.Application")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    // Application is still empty, so the rule above passes trivially for it. This test proves the rule
    // really detects violations by running it against Infrastructure, which must fail it.
    [Fact]
    public void Rule_detects_infrastructure_dependencies()
    {
        var result = Types.InAssembly(Assembly.Load("Scraper.Infrastructure"))
            .ShouldNot().HaveDependencyOnAny(InfrastructureNamespaces)
            .GetResult();

        Assert.False(result.IsSuccessful);
    }

    // The autoscaler (P14) only reads the queue length and Redis and runs docker compose: it must not pull in the browser
    // (Playwright) or touch the database (it has no Postgres settings).
    [Fact]
    public void Autoscaler_uses_neither_the_browser_nor_the_database()
    {
        var autoscaler = Assembly.Load("Scraper.Autoscaler");

        Assert.DoesNotContain(autoscaler.GetReferencedAssemblies(), name => name.Name == "Scraper.Infrastructure.Browser");
        var result = Types.InAssembly(autoscaler)
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.Playwright", "Scraper.Infrastructure.Browser")
            .GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    // ADR 0020: Application may use the model ports (Microsoft.Extensions.AI.Abstractions), but not the full
    // Microsoft.Extensions.AI package or a provider SDK. Domain uses none of them.
    [Fact]
    public void Application_references_only_the_AI_abstractions()
    {
        var references = Assembly.Load("Scraper.Application").GetReferencedAssemblies().Select(name => name.Name).ToList();

        Assert.Contains("Microsoft.Extensions.AI.Abstractions", references);
        Assert.DoesNotContain("Microsoft.Extensions.AI", references);
        Assert.DoesNotContain("Anthropic", references);
        Assert.DoesNotContain("OllamaSharp", references);
        Assert.DoesNotContain(
            Assembly.Load("Scraper.Domain").GetReferencedAssemblies(),
            name => name.Name!.StartsWith("Microsoft.Extensions.AI", StringComparison.Ordinal));
    }

    // Only the Worker references Scraper.Infrastructure.Ai (the same rule as Infrastructure.Browser).
    [Fact]
    public void Only_the_worker_references_the_AI_project()
    {
        Assert.Contains(Assembly.Load("Scraper.Worker").GetReferencedAssemblies(), name => name.Name == "Scraper.Infrastructure.Ai");
        foreach (var assembly in AssembliesWithoutModels)
        {
            var references = Assembly.Load(assembly).GetReferencedAssemblies();
            Assert.DoesNotContain(references, name => name.Name is "Scraper.Infrastructure.Ai" or "Anthropic" or "OllamaSharp");
        }
    }

    private static string Describe(TestResult result) =>
        "Forbidden dependencies in: " + string.Join(", ", result.FailingTypeNames ?? []);
}
