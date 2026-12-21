using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Tests;

/// <summary>
/// Expected amounts are hand-computed. Rounding is conservative and to 8 decimals: quantity rounds down
/// after keeping a 3e-8 safety margin, notional and fees round up on buys, proceeds round down on sells.
/// Example used below: budget 1001 at price 100 with a 0.1 % fee
///   quantity = floor8((1001 - 3e-8) / 1.001 / 100) = 9.99999999
///   notional = 999.999999, fee = ceil8(0.999999999) = 1, cost = 1000.999999.
/// </summary>
public sealed class TradingSimulationTests
{
    private static readonly FeeSchedule FeeOnly = new(0.001m, 0m);
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private static TradingSimulation RunningSimulation(decimal capital = 10_000m)
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), capital, null);
        simulation.MarkRunning();
        return simulation;
    }

    private static BuyResult BuyOrFail(TradingSimulation simulation, decimal price, decimal budget, FeeSchedule fees)
    {
        var result = simulation.Buy(new Price(price), budget, fees, Now);
        Assert.NotNull(result);
        return result;
    }

    private static int Decimals(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0xFF;

    [Fact]
    public void New_simulation_starts_with_all_capital_in_cash()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 5_000m, null);

        Assert.Equal(5_000m, simulation.CashBalance);
        Assert.Equal(0m, simulation.FeesPaid);
        Assert.Equal(0m, simulation.OpenQuantity);
    }

    [Fact]
    public void Buy_spends_budget_including_fee_and_opens_a_position()
    {
        var simulation = RunningSimulation();

        var result = BuyOrFail(simulation, 100m, 1_001m, FeeOnly);

        Assert.Equal(9.99999999m, simulation.OpenQuantity);
        Assert.Equal(8_999.000001m, simulation.CashBalance);   // 10000 - 999.999999 - 1
        Assert.Equal(1m, simulation.FeesPaid);

        Assert.Equal(TradeType.Buy, result.Trade.Type);
        Assert.Equal(9.99999999m, result.Trade.Amount.Value);
        Assert.Equal(1m, result.Trade.Fee);
        Assert.Equal(1m, result.Position.EntryFee);
        Assert.Equal(1_000.999999m, result.Position.CostBasis);
        Assert.Equal(PositionStatus.Open, result.Position.Status);
    }

    [Fact]
    public void Buy_never_spends_more_than_the_budget_or_the_cash()
    {
        var simulation = RunningSimulation(1_000m);

        Assert.Throws<InvalidOperationException>(() => simulation.Buy(new Price(100m), 1_000.01m, FeeOnly, Now));
        Assert.Equal(1_000m, simulation.CashBalance);

        // Spending all the cash at an awkward price must not leave a negative balance.
        BuyOrFail(simulation, 61_234.56789m, 1_000m, new FeeSchedule(0.001m, 0.0005m));
        Assert.True(simulation.CashBalance >= 0m);
    }

    [Fact]
    public void Buy_with_a_budget_below_the_minimum_quantity_does_nothing()
    {
        // Regression: leftover "dust" cash used to throw and abort the whole cycle.
        var simulation = RunningSimulation(10m);

        var result = simulation.Buy(new Price(61_234.57m), 0.00011m, FeeOnly, Now);

        Assert.Null(result);
        Assert.Equal(10m, simulation.CashBalance);
        Assert.Empty(simulation.Positions);
    }

    [Fact]
    public void Buy_checks_the_minimum_on_the_traded_notional_excluding_fees()
    {
        // A $10 budget with a 0.1 % fee only buys ~$9.99 of BTC, below a $10 minimum order.
        var simulation = RunningSimulation(40m);

        Assert.Null(simulation.Buy(new Price(100m), 10m, FeeOnly, Now, minNotional: 10m));
        Assert.Equal(40m, simulation.CashBalance);
        Assert.Empty(simulation.Positions);

        // With room for the fee on top, the notional reaches the minimum and the buy goes through.
        var result = simulation.Buy(new Price(100m), 10.02m, FeeOnly, Now, minNotional: 10m);
        Assert.NotNull(result);
        Assert.True(result!.Position.EntryNotional >= 10m);
    }

    [Fact]
    public void Buy_requires_a_running_simulation()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 1_000m, null);

        Assert.Throws<InvalidOperationException>(() => simulation.Buy(new Price(100m), 100m, FeeOnly, Now));

        simulation.MarkRunning();
        simulation.MarkPaused();
        Assert.Throws<InvalidOperationException>(() => simulation.Buy(new Price(100m), 100m, FeeOnly, Now));
    }

    [Fact]
    public void Buy_applies_slippage_to_the_execution_price()
    {
        var simulation = RunningSimulation();

        var result = BuyOrFail(simulation, 100m, 1_000m, new FeeSchedule(0m, 0.001m));

        Assert.Equal(100.1m, result.Trade.Price.Value);
    }

    [Fact]
    public void Selling_closes_every_open_position_with_net_pnl()
    {
        // Regression for the original bug: selling with several open lots used to throw
        // ("Position is already closed") and never sold anything.
        var simulation = RunningSimulation();
        var first = BuyOrFail(simulation, 100m, 1_001m, FeeOnly).Position;   // 9.99999999 @ 100, cost 999.999999 + fee 1
        var second = BuyOrFail(simulation, 200m, 2_002m, FeeOnly).Position;  // 9.99999999 @ 200, cost 1999.999998 + fee 2

        var sell = simulation.CloseAllPositions(new Price(150m), FeeOnly, Now.AddHours(1));

        Assert.NotNull(sell);
        Assert.Equal(TradeType.Sell, sell.Type);
        Assert.Equal(19.99999998m, sell.Amount.Value);
        Assert.Equal(3m, sell.Fee);                         // ceil8(1.4999999985) = 1.5, twice

        Assert.All(simulation.Positions, p => Assert.Equal(PositionStatus.Closed, p.Status));
        Assert.Empty(simulation.OpenPositions);
        Assert.Equal(497.4999995m, first.ProfitLoss);       // 1499.9999985 - 1.5 - 1000.999999
        Assert.Equal(-503.4999995m, second.ProfitLoss);     // 1499.9999985 - 1.5 - 2001.999998

        Assert.Equal(9_994m, simulation.CashBalance);       // 10000 + 497.4999995 - 503.4999995
        Assert.Equal(6m, simulation.FeesPaid);
    }

    [Fact]
    public void Selling_with_nothing_open_does_nothing()
    {
        var simulation = RunningSimulation();

        Assert.Null(simulation.CloseAllPositions(new Price(100m), FeeOnly, Now));
        Assert.Equal(10_000m, simulation.CashBalance);
    }

    [Fact]
    public void A_paused_simulation_can_still_be_flattened()
    {
        var simulation = RunningSimulation();
        BuyOrFail(simulation, 100m, 1_001m, FeeOnly);
        simulation.MarkPaused();

        Assert.NotNull(simulation.CloseAllPositions(new Price(100m), FeeOnly, Now));
        Assert.Equal(0m, simulation.OpenQuantity);
    }

    [Fact]
    public void Round_trip_at_the_same_price_loses_exactly_the_fees()
    {
        var simulation = RunningSimulation();
        BuyOrFail(simulation, 100m, 1_001m, FeeOnly);
        simulation.CloseAllPositions(new Price(100m), FeeOnly, Now);

        Assert.Equal(2m, simulation.FeesPaid);
        Assert.Equal(10_000m - simulation.FeesPaid, simulation.CashBalance);
    }

    [Fact]
    public void Every_amount_kept_by_the_account_has_at_most_8_decimals()
    {
        // Matches numeric(18,8) in PostgreSQL, so reloading never changes the numbers.
        var fees = new FeeSchedule(0.001m, 0.0005m);
        var simulation = RunningSimulation();
        BuyOrFail(simulation, 61_234.56789m, 2_345.6789m, fees);
        BuyOrFail(simulation, 59_876.54321m, 1_234.5678m, fees);
        simulation.CloseAllPositions(new Price(63_210.98765m), fees, Now);

        Assert.True(Decimals(simulation.CashBalance) <= 8);
        Assert.True(Decimals(simulation.FeesPaid) <= 8);
        Assert.All(simulation.Positions, p =>
        {
            Assert.True(Decimals(p.ProfitLoss) <= 8);
            Assert.True(Decimals(p.EntryFee) <= 8);
            Assert.True(Decimals(p.ExitFee) <= 8);
        });

        // Accounting identity: cash = initial + realized PnL once everything is closed.
        Assert.Equal(10_000m + simulation.Positions.Sum(p => p.ProfitLoss), simulation.CashBalance);
    }

    [Fact]
    public void Equity_marks_to_market_and_liquidation_value_pays_exit_costs()
    {
        var simulation = RunningSimulation();
        BuyOrFail(simulation, 100m, 1_001m, FeeOnly);  // cash 8999.000001, 9.99999999 units

        Assert.Equal(10_198.9999998m, simulation.Equity(new Price(120m)));                      // + 1199.9999988
        Assert.Equal(10_197.7999998m, simulation.LiquidationValue(new Price(120m), FeeOnly));   // + 1199.9999988 - 1.2
    }

    [Fact]
    public void Average_entry_price_is_quantity_weighted()
    {
        var simulation = RunningSimulation();
        var first = BuyOrFail(simulation, 100m, 1_001m, FeeOnly).Position;
        var second = BuyOrFail(simulation, 200m, 1_001m, FeeOnly).Position;

        var expected = (100m * first.Amount.Value + 200m * second.Amount.Value) / (first.Amount.Value + second.Amount.Value);
        Assert.Equal(expected, simulation.AverageEntryPrice);
        Assert.InRange(simulation.AverageEntryPrice, 133.333m, 133.334m);
    }

    [Fact]
    public void Each_closed_candle_is_decided_on_only_once()
    {
        var simulation = RunningSimulation();
        var candle = new DateTime(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc);

        Assert.True(simulation.TryBeginDecision(candle));
        Assert.False(simulation.TryBeginDecision(candle));                // same candle again
        Assert.False(simulation.TryBeginDecision(candle.AddHours(-4)));   // an older candle
        Assert.True(simulation.TryBeginDecision(candle.AddHours(4)));     // the next candle
        Assert.Equal(candle.AddHours(4), simulation.LastDecisionCandleUtc);
    }
}
