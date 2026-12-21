using BTSPlatform.Domain.Indicators;

namespace BTSPlatform.Domain.Tests;

public sealed class TechnicalIndicatorsTests
{
    [Fact]
    public void Ema_seeds_with_simple_average_then_smooths()
    {
        // Period 3: seed = avg(1,2,3) = 2; k = 0.5 -> 4*0.5 + 2*0.5 = 3 -> 5*0.5 + 3*0.5 = 4
        var ema = TechnicalIndicators.CalculateEma([1m, 2m, 3m, 4m, 5m], 3);

        Assert.Equal(4m, ema);
    }

    [Fact]
    public void Ema_of_constant_series_is_the_constant()
    {
        var ema = TechnicalIndicators.CalculateEma(Enumerable.Repeat(42m, 30).ToArray(), 12);

        Assert.Equal(42m, ema);
    }

    [Fact]
    public void Rsi_matches_hand_computed_wilder_value()
    {
        // Changes +1, -1, +2 with period 2:
        // seed avgGain = avgLoss = 0.5; then avgGain = (0.5 + 2) / 2 = 1.25, avgLoss = 0.5 / 2 = 0.25
        // RS = 5 -> RSI = 100 - 100 / 6 = 83.3333
        var rsi = TechnicalIndicators.CalculateRsi([10m, 11m, 10m, 12m], 2);

        Assert.Equal(83.3333m, Math.Round(rsi, 4));
    }

    [Fact]
    public void Rsi_is_100_when_price_only_rises()
    {
        var rsi = TechnicalIndicators.CalculateRsi([1m, 2m, 3m, 4m, 5m, 6m], 3);

        Assert.Equal(100m, rsi);
    }

    [Fact]
    public void Rsi_requires_more_points_than_its_period()
    {
        Assert.Throws<ArgumentException>(() => TechnicalIndicators.CalculateRsi([1m, 2m, 3m], 3));
    }

    [Fact]
    public void Macd_of_constant_series_is_zero()
    {
        var (macd, signal, histogram) = TechnicalIndicators.CalculateMacd(
            Enumerable.Repeat(100m, 40).ToArray(), 12, 26, 9);

        Assert.Equal(0m, macd);
        Assert.Equal(0m, signal);
        Assert.Equal(0m, histogram);
    }
}
