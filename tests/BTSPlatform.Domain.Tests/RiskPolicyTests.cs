using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Services;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Tests;

public sealed class RiskPolicyTests
{
    private static readonly FeeSchedule NoFees = FeeSchedule.None;
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private static RiskLimits Limits(
        decimal orderSize = 0.25m,
        decimal maxExposure = 1.0m,
        decimal minNotional = 10m) =>
        new(orderSize, maxExposure, 0.05m, 0.10m, minNotional, TimeSpan.FromHours(1));

    private static TradingSimulation RunningSimulation(decimal capital = 10_000m)
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), capital, null);
        simulation.MarkRunning();
        return simulation;
    }

    [Fact]
    public void Buy_budget_is_a_fraction_of_equity()
    {
        var budget = RiskPolicy.CalculateBuyBudget(RunningSimulation(), new Price(100m), Limits());

        Assert.Equal(2_500m, budget);
    }

    [Fact]
    public void Buy_budget_respects_max_exposure()
    {
        var simulation = RunningSimulation();
        simulation.Buy(new Price(100m), 4_000m, NoFees, Now);  // 40 % exposed

        var budget = RiskPolicy.CalculateBuyBudget(simulation, new Price(100m), Limits(maxExposure: 0.5m));

        Assert.Equal(1_000m, Math.Round(budget, 4));  // only ~10 % room left
    }

    [Fact]
    public void Buy_budget_never_exceeds_cash()
    {
        var simulation = RunningSimulation();
        simulation.Buy(new Price(100m), 9_000m, NoFees, Now);  // 1000 cash left

        var budget = RiskPolicy.CalculateBuyBudget(simulation, new Price(100m), Limits(orderSize: 0.5m));

        Assert.Equal(1_000m, Math.Round(budget, 4));  // ~1000 cash left
    }

    [Fact]
    public void Buy_budget_is_zero_below_minimum_order()
    {
        var budget = RiskPolicy.CalculateBuyBudget(RunningSimulation(20m), new Price(100m), Limits(minNotional: 10m));

        Assert.Equal(0m, budget);  // 25 % of 20 = 5 < 10
    }

    [Fact]
    public void No_exit_when_flat()
    {
        Assert.Equal(ProtectiveExit.None, RiskPolicy.EvaluateProtectiveExit(RunningSimulation(), new Price(1m), Limits()));
    }

    [Theory]
    [InlineData(95, ProtectiveExit.StopLoss)]
    [InlineData(96, ProtectiveExit.None)]
    [InlineData(109, ProtectiveExit.None)]
    [InlineData(110, ProtectiveExit.TakeProfit)]
    public void Exits_on_stop_loss_and_take_profit_from_average_entry(int price, ProtectiveExit expected)
    {
        var simulation = RunningSimulation();
        simulation.Buy(new Price(100m), 1_000m, NoFees, Now);  // average entry 100; stop 5 %, take 10 %

        Assert.Equal(expected, RiskPolicy.EvaluateProtectiveExit(simulation, new Price(price), Limits()));
    }

    [Fact]
    public void Percentages_written_as_whole_numbers_are_rejected()
    {
        // The production config had StopLossPercent = 5.0 (meant 5 %), i.e. a 500 % stop that never fired.
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new RiskLimits(0.25m, 1m, 5.0m, 0.10m, 10m, TimeSpan.Zero));
    }
}
