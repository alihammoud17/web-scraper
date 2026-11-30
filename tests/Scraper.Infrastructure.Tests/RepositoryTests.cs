using System.Text.RegularExpressions;

namespace Scraper.Infrastructure.Tests;

/// <summary>Checks on repository files that no compiler sees.</summary>
public partial class RepositoryTests
{
    // Each Microsoft.Playwright version drives one exact browser build; the worker image must ship that build, or the
    // worker fails at the first navigation with "Executable doesn't exist" (ADR 0005).
    [Fact]
    public void The_worker_image_tag_equals_the_playwright_package_version()
    {
        var root = RepositoryRoot();
        var package = PackageVersion().Match(File.ReadAllText(Path.Combine(root, "Directory.Packages.props")));
        var image = ImageTag().Match(File.ReadAllText(Path.Combine(root, "src", "Scraper.Worker", "Dockerfile")));

        Assert.True(package.Success, "Microsoft.Playwright not found in Directory.Packages.props");
        Assert.True(image.Success, "playwright/dotnet image not found in the worker Dockerfile");
        Assert.Equal(package.Groups[1].Value, image.Groups[1].Value);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
            {
                return directory.FullName;
            }
        }
        throw new InvalidOperationException("The repository root (Directory.Packages.props) was not found.");
    }

    [GeneratedRegex("""<PackageVersion Include="Microsoft.Playwright" Version="([^"]+)" />""")]
    private static partial Regex PackageVersion();

    [GeneratedRegex(@"FROM mcr\.microsoft\.com/playwright/dotnet:v([0-9.]+)-")]
    private static partial Regex ImageTag();
}
