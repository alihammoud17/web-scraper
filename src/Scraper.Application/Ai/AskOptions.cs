namespace Scraper.Application.Ai;

/// <summary>
/// Settings of <c>/ask</c> (P18a), from <c>Ask__*</c>. The worker's: the most tokens the answer may use
/// (<c>Ask__MaxOutputTokens</c>, compose <c>ASK_MAX_OUTPUT_TOKENS</c>); an answer cut off at the limit is an error.
/// </summary>
public sealed class AskOptions
{
    public const string Section = "Ask";

    public int MaxOutputTokens { get; set; } = 600;
}
