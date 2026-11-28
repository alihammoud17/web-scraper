using Scraper.Domain.Sites;

namespace Scraper.Domain.Tests;

public class RateLimitTests
{
    [Theory]
    [InlineData("0.2")]
    [InlineData("5")]
    [InlineData("200")] // the local benchmark site (testsite-bench)
    public void Accepts_rates_up_to_the_ceiling(string rate)
    {
        var requestsPerSecond = decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(requestsPerSecond, new RateLimit(requestsPerSecond).RequestsPerSecond);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("200.01")]
    public void Rejects_zero_negative_and_absurd_rates(string rate)
    {
        var requestsPerSecond = decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Throws<ArgumentOutOfRangeException>(() => new RateLimit(requestsPerSecond));
    }
}
