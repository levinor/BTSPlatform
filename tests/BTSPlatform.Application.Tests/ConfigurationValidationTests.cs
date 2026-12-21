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
}
