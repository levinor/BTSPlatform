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
        new(orderSize, maxExposure, 0.05m, 0.10m, minNotional);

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
        Assert.Null(RiskPolicy.EvaluateProtectiveExit(RunningSimulation(), MarketMove.AtPrice(1m), Limits()));
    }

    private static TradingSimulation InvestedAt100()
    {
        var simulation = RunningSimulation();
        simulation.Buy(new Price(100m), 1_000m, NoFees, Now);  // average entry 100; stop at 95, take at 110
        return simulation;
    }

    [Theory]
    [InlineData(95, ProtectiveExit.StopLoss)]
    [InlineData(96, null)]
    [InlineData(109, null)]
    [InlineData(110, ProtectiveExit.TakeProfit)]
    public void Live_price_exits_on_stop_loss_and_take_profit_at_that_price(int price, ProtectiveExit? expected)
    {
        var exit = RiskPolicy.EvaluateProtectiveExit(InvestedAt100(), MarketMove.AtPrice(price), Limits());

        Assert.Equal(expected, exit?.Kind);
        if (exit is not null)
        {
            Assert.Equal(price, exit.FillPrice.Value);
        }
    }

    [Fact]
    public void Candle_low_touching_the_stop_sells_at_the_stop_level_even_if_it_closes_higher()
    {
        var candle = new Candle(Now, open: 100m, high: 101m, low: 94m, close: 100m, volume: 1m);

        var exit = RiskPolicy.EvaluateProtectiveExit(InvestedAt100(), MarketMove.FromCandle(candle), Limits());

        Assert.Equal(ProtectiveExit.StopLoss, exit?.Kind);
        Assert.Equal(95m, exit!.FillPrice.Value);
    }

    [Fact]
    public void Gap_below_the_stop_fills_at_the_open_not_at_the_stop_level()
    {
        var candle = new Candle(Now, open: 90m, high: 92m, low: 88m, close: 91m, volume: 1m);

        var exit = RiskPolicy.EvaluateProtectiveExit(InvestedAt100(), MarketMove.FromCandle(candle), Limits());

        Assert.Equal(ProtectiveExit.StopLoss, exit?.Kind);
        Assert.Equal(90m, exit!.FillPrice.Value);
    }

    [Fact]
    public void Candle_high_touching_the_take_profit_sells_at_the_take_level()
    {
        var candle = new Candle(Now, open: 105m, high: 112m, low: 104m, close: 106m, volume: 1m);

        var exit = RiskPolicy.EvaluateProtectiveExit(InvestedAt100(), MarketMove.FromCandle(candle), Limits());

        Assert.Equal(ProtectiveExit.TakeProfit, exit?.Kind);
        Assert.Equal(110m, exit!.FillPrice.Value);
    }

    [Fact]
    public void Gap_above_the_take_profit_fills_at_the_open_even_if_the_candle_later_falls_through_the_stop()
    {
        // The price was already above the take-profit at the open, so that exit happened first.
        var candle = new Candle(Now, open: 112m, high: 113m, low: 93m, close: 94m, volume: 1m);

        var exit = RiskPolicy.EvaluateProtectiveExit(InvestedAt100(), MarketMove.FromCandle(candle), Limits());

        Assert.Equal(ProtectiveExit.TakeProfit, exit?.Kind);
        Assert.Equal(112m, exit!.FillPrice.Value);
    }

    [Fact]
    public void Candle_touching_both_levels_assumes_the_stop_loss()
    {
        // The order inside the candle is unknown: assume the worse outcome.
        var candle = new Candle(Now, open: 100m, high: 111m, low: 94m, close: 100m, volume: 1m);

        var exit = RiskPolicy.EvaluateProtectiveExit(InvestedAt100(), MarketMove.FromCandle(candle), Limits());

        Assert.Equal(ProtectiveExit.StopLoss, exit?.Kind);
        Assert.Equal(95m, exit!.FillPrice.Value);
    }

    [Fact]
    public void Percentages_written_as_whole_numbers_are_rejected()
    {
        // The production config had StopLossPercent = 5.0 (meant 5 %), i.e. a 500 % stop that never fired.
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new RiskLimits(0.25m, 1m, 5.0m, 0.10m, 10m));
    }
}
