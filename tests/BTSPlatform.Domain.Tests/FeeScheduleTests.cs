using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Tests;

public sealed class FeeScheduleTests
{
    [Fact]
    public void Slippage_makes_buys_more_expensive_and_sells_cheaper()
    {
        var fees = new FeeSchedule(0.001m, 0.0005m);

        Assert.Equal(100.05m, fees.BuyExecutionPrice(100m));
        Assert.Equal(99.95m, fees.SellExecutionPrice(100m));
    }

    [Fact]
    public void Fee_is_a_fraction_of_the_notional()
    {
        var fees = new FeeSchedule(0.001m, 0m);

        Assert.Equal(1m, fees.FeeFor(1000m));
    }

    [Theory]
    [InlineData(-0.001, 0)]
    [InlineData(1, 0)]
    [InlineData(0.001, -0.1)]
    [InlineData(0.001, 1)]
    public void Rejects_rates_outside_zero_to_one(double feeRate, double slippageRate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FeeSchedule((decimal)feeRate, (decimal)slippageRate));
    }
}
