namespace Scraper.Api.Tests;

/// <summary><c>Scraper.Contracts</c> holds DTOs only and references no other project, so the Web can share it safely.</summary>
public class ContractsTests
{
    [Fact]
    public void Contracts_reference_no_other_project()
    {
        var references = typeof(Contracts.HealthResponse).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(name => name.StartsWith("Scraper.", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(references);
    }
}
