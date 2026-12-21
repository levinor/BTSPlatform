using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Tests;

public sealed class TimeframeTests
{
    [Theory]
    [InlineData("1h", 60)]
    [InlineData("4h", 240)]
    [InlineData("1d", 1440)]
    public void Parses_exchange_codes(string code, int minutes)
    {
        var timeframe = Timeframe.Parse(code);

        Assert.Equal(code, timeframe.Code);
        Assert.Equal(TimeSpan.FromMinutes(minutes), timeframe.Duration);
    }

    [Theory]
    [InlineData("")]
    [InlineData("3h")]
    [InlineData("4H")]
    public void Unknown_codes_are_rejected(string code)
    {
        Assert.Throws<ArgumentException>(() => Timeframe.Parse(code));
    }

    [Fact]
    public void A_candle_closes_one_timeframe_after_it_opens()
    {
        var open = new DateTime(2026, 12, 21, 8, 0, 0, DateTimeKind.Utc);

        Assert.Equal(open.AddHours(4), Timeframe.FourHours.CloseTimeOf(open));
    }
}
