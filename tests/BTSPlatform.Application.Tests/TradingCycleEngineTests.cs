using BTSPlatform.Application.Services;
using BTSPlatform.Application.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Services;
using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Tests;

public sealed class TradingCycleEngineTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly RiskLimits Limits = new(0.25m, 1.0m, 0.05m, 0.10m, 10m);

    private static TradingCycleEngine Engine() => new(new SimulatedBroker(new FixedFeeScheduleProvider(FeeSchedule.None)));

    private static TradingSimulation RunningSimulation()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        return simulation;
    }

    private static Candle Flat(int index, decimal price) =>
        new(Start.AddHours(4 * index), price, price, price, price, 1m);

    private static CycleContext Context(IStrategy strategy, IReadOnlyList<Candle> candles, MarketMove move) =>
        new(strategy, Limits, candles, move, Start.AddDays(10));

    [Fact]
    public async Task Decides_once_per_closed_candle_however_often_the_cycle_runs()
    {
        var strategy = new ScriptedStrategy(SignalType.Buy);
        var simulation = RunningSimulation();
        var candles = new[] { Flat(0, 100m) };

        var first = await Engine().RunAsync(simulation, Context(strategy, candles, MarketMove.AtPrice(100m)), CancellationToken.None);
        var second = await Engine().RunAsync(simulation, Context(strategy, candles, MarketMove.AtPrice(100m)), CancellationToken.None);

        Assert.Equal(SignalType.Buy, first.Decision);
        Assert.Single(first.Trades);
        Assert.Null(second.Decision);
        Assert.Empty(second.Trades);
        Assert.Empty(second.Signals);
        Assert.Equal(1, strategy.Calls);
    }

    [Fact]
    public async Task A_new_closed_candle_triggers_a_new_decision()
    {
        var strategy = new ScriptedStrategy(SignalType.Hold);
        var simulation = RunningSimulation();

        await Engine().RunAsync(simulation, Context(strategy, [Flat(0, 100m)], MarketMove.AtPrice(100m)), CancellationToken.None);
        var next = await Engine().RunAsync(simulation, Context(strategy, [Flat(0, 100m), Flat(1, 101m)], MarketMove.AtPrice(101m)), CancellationToken.None);

        Assert.Equal(SignalType.Hold, next.Decision);
        Assert.Equal(2, strategy.Calls);
        Assert.Equal(Start.AddHours(4), simulation.LastDecisionCandleUtc);
    }

    [Fact]
    public async Task Stops_are_checked_on_every_cycle_even_without_a_new_candle()
    {
        var simulation = RunningSimulation();
        var candles = new[] { Flat(0, 100m) };
        await Engine().RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Buy), candles, MarketMove.AtPrice(100m)), CancellationToken.None);

        // Same candle (no decision due), but the live price fell through the 5 % stop.
        var outcome = await Engine().RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Buy), candles, MarketMove.AtPrice(94m)), CancellationToken.None);

        Assert.Equal(ProtectiveExit.StopLoss, outcome.ProtectiveExit);
        Assert.Null(outcome.Decision);
        Assert.Empty(simulation.OpenPositions);
        Assert.Equal(TradeType.Sell, Assert.Single(outcome.Trades).Type);
        Assert.Contains("Stop-loss", Assert.Single(outcome.Signals).Reason);
    }

    [Fact]
    public async Task Sell_without_a_position_and_buy_without_cash_become_hold_with_the_reason()
    {
        var simulation = RunningSimulation();

        var sell = await Engine().RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Sell), [Flat(0, 100m)], MarketMove.AtPrice(100m)), CancellationToken.None);

        Assert.Equal(SignalType.Sell, sell.Decision);
        var signal = Assert.Single(sell.Signals);
        Assert.Equal(SignalType.Hold, signal.Type);
        Assert.Contains("no open position", signal.Reason);

        // Spend everything, then ask to buy again on the next candle.
        var fullyInvested = new TradingCycleEngine(new SimulatedBroker(new FixedFeeScheduleProvider(FeeSchedule.None)));
        simulation.Buy(new Price(100m), simulation.CashBalance, FeeSchedule.None, Start);
        var buy = await fullyInvested.RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Buy), [Flat(0, 100m), Flat(1, 100m)], MarketMove.AtPrice(100m)), CancellationToken.None);

        Assert.Equal(SignalType.Hold, Assert.Single(buy.Signals).Type);
        Assert.Contains("Buy skipped", buy.Signals[0].Reason);
        Assert.Empty(buy.Trades);
    }

    [Fact]
    public async Task Paused_simulations_do_nothing()
    {
        var simulation = RunningSimulation();
        simulation.MarkPaused();
        var strategy = new ScriptedStrategy(SignalType.Buy);

        var outcome = await Engine().RunAsync(simulation, Context(strategy, [Flat(0, 100m)], MarketMove.AtPrice(100m)), CancellationToken.None);

        Assert.Empty(outcome.Signals);
        Assert.Equal(0, strategy.Calls);
        Assert.Null(simulation.LastDecisionCandleUtc);
    }

    [Fact]
    public async Task A_candle_that_closed_too_long_ago_is_claimed_without_acting_and_the_next_one_is_decided()
    {
        var strategy = new ScriptedStrategy(SignalType.Buy);
        var simulation = RunningSimulation();
        var maxDelay = TimeSpan.FromMinutes(15);

        // Started 2 h after candle 0 closed: acting now would trade on a stale candle at today's price.
        var late = await Engine().RunAsync(
            simulation,
            new CycleContext(strategy, Limits, [Flat(0, 100m)], MarketMove.AtPrice(100m), Start.AddHours(6), maxDelay),
            CancellationToken.None);

        // Candle 1 closes at 08:00; the cycle one minute later decides on it.
        var onTime = await Engine().RunAsync(
            simulation,
            new CycleContext(strategy, Limits, [Flat(0, 100m), Flat(1, 100m)], MarketMove.AtPrice(100m), Start.AddHours(8).AddMinutes(1), maxDelay),
            CancellationToken.None);

        Assert.Null(late.Decision);
        Assert.Empty(late.Trades);
        var waiting = Assert.Single(late.Signals);
        Assert.Equal(SignalType.Hold, waiting.Type);
        Assert.Contains("waiting for the next candle", waiting.Reason);

        Assert.Equal(SignalType.Buy, onTime.Decision);
        Assert.Single(onTime.Trades);
        Assert.Equal(1, strategy.Calls);
    }

    [Fact]
    public async Task The_stop_signal_reports_the_executed_price_after_slippage()
    {
        var engine = new TradingCycleEngine(new SimulatedBroker(new FixedFeeScheduleProvider(new FeeSchedule(0m, 0.01m))));
        var simulation = RunningSimulation();
        await engine.RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Buy), [Flat(0, 100m)], MarketMove.AtPrice(100m)), CancellationToken.None);

        var outcome = await engine.RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Buy), [Flat(0, 100m)], MarketMove.AtPrice(90m)), CancellationToken.None);

        var trade = Assert.Single(outcome.Trades);
        Assert.NotEqual(90m, trade.Price.Value);
        Assert.Contains($"sold at {trade.Price.Value}.", Assert.Single(outcome.Signals).Reason);
    }

    [Fact]
    public async Task Stops_still_work_on_a_cycle_without_candles()
    {
        var simulation = RunningSimulation();
        await Engine().RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Buy), [Flat(0, 100m)], MarketMove.AtPrice(100m)), CancellationToken.None);

        var outcome = await Engine().RunAsync(simulation, Context(new ScriptedStrategy(SignalType.Buy), [], MarketMove.AtPrice(111m)), CancellationToken.None);

        Assert.Equal(ProtectiveExit.TakeProfit, outcome.ProtectiveExit);
        Assert.Null(outcome.Decision);
        Assert.Empty(simulation.OpenPositions);
    }

    /// <summary>Always answers the same action and counts how often it was asked.</summary>
    private sealed class ScriptedStrategy(SignalType action) : IStrategy
    {
        public int Calls { get; private set; }
        public int MinimumCandles => 1;

        public StrategyDecision Decide(IReadOnlyList<Candle> closedCandles)
        {
            Calls++;
            return new StrategyDecision(action, $"scripted {action}");
        }
    }
}
