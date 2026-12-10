using Scraper.Domain.Content;
using Scraper.Domain.Urls;

namespace Scraper.Application.Tests;

/// <summary>Versions built from blocks, for the chunker tests.</summary>
internal static class ChunkTestData
{
    public static readonly NormalizedUrl Url = NormalizedUrl.Create("http://testsite:8080/pages/chunking");

    public static DocumentVersion Version(string title, params Block[] blocks) =>
        DocumentVersion.Create(Guid.CreateVersion7(), 1, new DocumentContent(title, null, new TestSiteFields(), blocks), DateTimeOffset.UnixEpoch);

    /// <summary>Whole short sentences, at least <paramref name="chars"/> characters in all.</summary>
    public static string Sentences(int chars, string word = "Lorem")
    {
        var sentences = new List<string>();
        for (var i = 1; sentences.Sum(s => s.Length + 1) < chars; i++)
        {
            sentences.Add($"{word} ipsum dolor sit {i:D3}.");
        }
        return string.Join(" ", sentences);
    }

    /// <summary>A pipeline steps table with <paramref name="rows"/> rows.</summary>
    public static TableBlock Table(int rows) =>
        new("Steps", ["Name", "Description"], Enumerable.Range(1, rows).Select(i => new[] { $"step-{i:D3}", $"Runs step {i} of the pipeline on an agent" }));

    public static IReadOnlyList<string> RowLines(TableBlock table) => [.. table.Rows.Select(r => "| " + string.Join(" | ", r) + " |")];

    public const string HeaderLine = "| Name | Description |";
}
