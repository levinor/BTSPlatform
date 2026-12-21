using BTSPlatform.Application.Configuration;

namespace BTSPlatform.Application.Tests;

public sealed class ConfigurationValidationTests
{
    [Fact]
    public void Default_risk_settings_are_valid()
    {
        Assert.True(new RiskOptionsValidator().Validate(null, new RiskOptions()).Succeeded);
    }

    [Fact]
    public void Old_production_values_written_as_whole_percentages_are_rejected()
    {
        // appsettings.Production.json used StopLossPercent 5.0 / TakeProfitPercent 10.0 meaning 5 % / 10 %.
        var result = new RiskOptionsValidator().Validate(null, new RiskOptions { StopLossPercent = 5.0m, TakeProfitPercent = 10.0m });

        Assert.True(result.Failed);
        Assert.Contains("Risk", result.FailureMessage);
    }

    [Theory]
    [InlineData(0, 1)]       // order size 0 %
    [InlineData(1.5, 1)]     // order size 150 %
    [InlineData(0.25, 0)]    // no exposure allowed
    [InlineData(0.25, 2)]    // 200 % exposure (leverage)
    public void Order_size_and_exposure_must_be_fractions(double orderSize, double maxExposure)
    {
        var options = new RiskOptions { OrderSizeFraction = (decimal)orderSize, MaxExposureFraction = (decimal)maxExposure };

        Assert.True(new RiskOptionsValidator().Validate(null, options).Failed);
    }

    [Theory]
    [InlineData(0.0005, "Binance", true)]
    [InlineData(-0.001, "Binance", false)]
    [InlineData(1, "Binance", false)]
    [InlineData(0.0005, "", false)]
    public void Fee_settings_are_validated(double slippage, string exchange, bool valid)
    {
        var result = new FeeOptionsValidator().Validate(null, new FeeOptions { SlippageRate = (decimal)slippage, DefaultExchange = exchange });

        Assert.Equal(valid, result.Succeeded);
    }

    [Fact]
    public void Default_strategy_settings_are_valid()
    {
        Assert.True(new TradingDecisionOptionsValidator().Validate(null, new TradingDecisionOptions()).Succeeded);
    }

    [Theory]
    [InlineData("4h", 200, 26, 12, true)]
    [InlineData("3h", 200, 26, 12, false)]    // unsupported timeframe
    [InlineData("4h", 10, 26, 12, false)]     // not enough history for EMA 26 + MACD 9
    [InlineData("4h", 5000, 26, 12, false)]   // more than one exchange page
    [InlineData("4h", 200, 12, 26, false)]    // slow EMA faster than fast EMA
    public void Strategy_settings_are_validated(string timeframe, int history, int slow, int fast, bool valid)
    {
        var options = new TradingDecisionOptions
        {
            Timeframe = timeframe,
            HistoryCandles = history,
            EmaSlowPeriod = slow,
            EmaFastPeriod = fast
        };

        var result = new TradingDecisionOptionsValidator().Validate(null, options);

        Assert.Equal(valid, result.Succeeded);
        if (!valid)
        {
            Assert.Contains("TradingDecision", result.FailureMessage);
        }
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    public void Max_decision_delay_must_be_positive(int minutes, bool valid)
    {
        var result = new TradingDecisionOptionsValidator().Validate(
            null, new TradingDecisionOptions { MaxDecisionDelayMinutes = minutes });

        Assert.Equal(valid, result.Succeeded);
    }
}
