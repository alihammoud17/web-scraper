using Scraper.Application.Search;

namespace Scraper.Application.Tests;

/// <summary>Retrieved chunks for the /ask tests (P18a): ids, URLs and titles follow from the key.</summary>
internal static class AskTestData
{
    public static RetrievedChunk Chunk(
        string key, string site = "jenkins-io", double? distance = 0.2, string? licence = "CC BY-SA 4.0",
        string? text = null, int? keywordPosition = null, int? vectorPosition = null) => new(
        Id(key), Guid.Parse($"00000000-0000-0000-0001-{Hex(key)}"), site, $"https://{site}.example/{key}", $"Title {key}",
        ["Guide", key], text ?? $"Text of {key}.", $"Snippet of \u0002{key}\u0003 <b>", licence,
        keywordPosition, vectorPosition, keywordPosition is null ? null : 0.1, distance);

    public static Guid Id(string key) => Guid.Parse($"00000000-0000-0000-0000-{Hex(key)}");

    private static string Hex(string key) =>
        Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(key.PadLeft(6, '0')[..6])).ToLowerInvariant();
}
