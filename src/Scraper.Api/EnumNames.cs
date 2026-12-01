namespace Scraper.Api;

/// <summary>Parses an enum from its name only (case-insensitive): "running" works, "2" doesn't.</summary>
public static class EnumNames
{
    public static bool TryParse<TEnum>(string value, out TEnum result)
        where TEnum : struct, Enum
    {
        result = default;
        return !string.IsNullOrWhiteSpace(value) && !char.IsAsciiDigit(value.Trim()[0]) && !value.Trim().StartsWith('-')
            && Enum.TryParse(value, ignoreCase: true, out result) && Enum.IsDefined(result);
    }
}
