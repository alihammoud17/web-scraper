namespace Scraper.Application.Ai;

/// <summary>
/// Settings of <c>/ask</c> (P18a), from <c>Ask__*</c> (compose <c>ASK_*</c>). The worker's: the most tokens an answer may
/// use (an answer cut off at the limit is an error). The API's: questions per user a minute, the longest question, and the
/// daily model budget in US dollars, summed from <c>model_calls</c> since 00:00 UTC.
/// </summary>
public sealed class AskOptions
{
    public const string Section = "Ask";

    public int MaxOutputTokens { get; set; } = 600;

    public int RequestsPerMinute { get; set; } = 5;

    public int MaxQuestionChars { get; set; } = 500;

    public decimal DailyCostCapUsd { get; set; } = 1.00m;
}
