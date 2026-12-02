using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Scraper.Api.Tests;

/// <summary>
/// The committed <c>src/Scraper.Api/openapi.json</c> is the API's published contract and the source of the web UI's
/// generated TypeScript types, so it must equal what the API serves. After an intended API change, regenerate it with
/// <c>SCRAPER_UPDATE_OPENAPI=1 dotnet test --filter OpenApiSnapshot</c> and commit the file.
/// </summary>
public class OpenApiSnapshotTests
{
    public const string UpdateVariable = "SCRAPER_UPDATE_OPENAPI";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public async Task The_committed_openapi_document_matches_the_api()
    {
        await using var factory = new ApiFactory();
        var served = await factory.CreateClient().GetStringAsync("/openapi/v1.json");
        var normalized = JsonNode.Parse(served)!.ToJsonString(Indented).ReplaceLineEndings("\n") + "\n";
        var path = Path.Combine(RepositoryRoot(), "src", "Scraper.Api", "openapi.json");

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            await File.WriteAllTextAsync(path, normalized);
        }

        Assert.True(File.Exists(path), $"{path} is missing. Run: {UpdateVariable}=1 dotnet test --filter OpenApiSnapshot");
        var committed = (await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n");
        Assert.True(
            committed == normalized,
            $"src/Scraper.Api/openapi.json is out of date with the API. Run: {UpdateVariable}=1 dotnet test --filter OpenApiSnapshot, "
            + "then regenerate the web types (pnpm gen:api in src/Scraper.Web) and commit both.");
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "DistributedScraper.slnx")))
            {
                return dir.FullName;
            }
        }
        throw new InvalidOperationException("Repository root (DistributedScraper.slnx) not found.");
    }
}
