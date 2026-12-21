using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Tests;

public sealed class IndicatorScoreStrategyTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static IndicatorScoreStrategy Strategy(int buyThreshold = 1, int sellThreshold = -1) =>
        new(new IndicatorStrategySettings(14, 12, 26, 9, 30m, 70m, buyThreshold, sellThreshold));

    private static IReadOnlyList<Candle> Candles(IEnumerable<decimal> closes) =>
        closes.Select((close, i) => new Candle(Start.AddHours(4 * i), close, close, close, close, 1m)).ToArray();

    [Fact]
    public void Holds_until_there_are_enough_candles_for_the_indicators()
    {
        var strategy = Strategy();
        var candles = Candles(Enumerable.Range(0, strategy.MinimumCandles - 1).Select(i => 100m + i));

        var decision = strategy.Decide(candles);

        Assert.Equal(SignalType.Hold, decision.Action);
        Assert.Contains("Not enough closed candles", decision.Reason);
    }

    [Fact]
    public void Steady_uptrend_is_a_buy_and_steady_downtrend_a_sell()
    {
        // Accelerating trends: EMA and MACD both point the trend way (+2 / -2) while RSI sits at the
        // opposite extreme (-1 / +1), so the score is +1 (buy) and -1 (sell).
        var up = Candles(Enumerable.Range(0, 80).Select(i => 100m + 0.01m * i * i));
        var down = Candles(Enumerable.Range(0, 80).Select(i => 300m - 0.01m * i * i));

        Assert.Equal(SignalType.Buy, Strategy().Decide(up).Action);
        Assert.Equal(SignalType.Sell, Strategy().Decide(down).Action);
    }

    [Fact]
    public void Same_candles_always_give_the_same_decision()
    {
        var candles = Candles(Enumerable.Range(0, 120).Select(i => 100m + 10m * (decimal)Math.Sin(i / 7.0)));

        var first = Strategy().Decide(candles);
        var second = Strategy().Decide(candles);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Decision_reason_explains_the_score()
    {
        var candles = Candles(Enumerable.Range(0, 80).Select(i => 100m + 0.01m * i * i));

        var decision = Strategy().Decide(candles);

        Assert.Contains("EMA trend is bullish", decision.Reason);
        Assert.Contains("Score=", decision.Reason);
        Assert.DoesNotContain("ML", decision.Reason);
    }

    [Theory]
    [InlineData(1, 12, 26, 9, 30, 70, 1, -1)]   // RSI period too short
    [InlineData(14, 26, 12, 9, 30, 70, 1, -1)]  // slow EMA not slower than fast
    [InlineData(14, 12, 26, 9, 70, 30, 1, -1)]  // oversold above overbought
    [InlineData(14, 12, 26, 9, 30, 70, -1, 1)]  // buy threshold below sell threshold
    [InlineData(int.MaxValue, 12, 26, 9, 30, 70, 1, -1)]   // period so long that the history needed would overflow
    [InlineData(14, 12, int.MaxValue, 9, 30, 70, 1, -1)]
    public void Invalid_settings_are_rejected(
        int rsi, int fast, int slow, int signal, int oversold, int overbought, int buy, int sell)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new IndicatorStrategySettings(rsi, fast, slow, signal, oversold, overbought, buy, sell));
    }
}
