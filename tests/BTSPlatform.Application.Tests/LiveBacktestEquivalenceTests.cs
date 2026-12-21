using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Services;
using BTSPlatform.Application.Trading;
using BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Tests;

/// <summary>
/// The proof that there is a single engine: the same history, replayed candle by candle through the
/// live path (fake clock ticking at each candle close) and through the backtest, must produce the
/// same trades, fees and final value.
/// Stops are set so wide that they never fire: by design the backtest checks stops against each
/// candle's low/high while live only sees the ticks it observes, so stops are covered by their own tests.
/// </summary>
public sealed class LiveBacktestEquivalenceTests
{
    private const decimal Capital = 10_000m;
    private static readonly FeeSchedule Fees = new(0.001m, 0.0005m);

    private static readonly RiskOptions Risk = new()
    {
        OrderSizeFraction = 0.25m,
        MaxExposureFraction = 1.0m,
        StopLossPercent = 0.9m,
        TakeProfitPercent = 0.99m,
        MinOrderNotional = 10m
    };

    private static readonly TradingDecisionOptions Strategy = new() { HistoryCandles = 60 };

    private static decimal[] Wave(int count) =>
        Enumerable.Range(0, count)
            .Select(i => Math.Round(100m + 15m * (decimal)Math.Sin(i / 6.0) + 8m * (decimal)Math.Sin(i / 17.0) + i * 0.05m, 2))
            .ToArray();

    [Fact]
    public async Task Live_cycle_and_backtest_produce_identical_results_on_the_same_history()
    {
        var closes = Wave(300);
        var feeProvider = new FixedFeeScheduleProvider(Fees);

        // Live: the runner ticks right after each candle closes, at that candle's close price.
        var live = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), Capital, null);
        live.MarkRunning();
        var candles = FakeCandleFeed.FromCloses(closes, live.Timeframe);
        var clock = new FakeClock(FakeCandleFeed.Start);
        var store = new InMemoryStore();
        var cycle = new LiveTradingCycle(
            new FakeSimulationRepository(live),
            store,
            store,
            store,
            store,
            store,
            new FakeCandleFeed(candles, live.Timeframe, clock),
            clock,
            new TradingCycleEngine(new SimulatedBroker(feeProvider)),
            new IndicatorScoreStrategy(Strategy.ToStrategySettings()),
            Options.Create(Risk),
            Options.Create(Strategy));

        var liveEquity = new Dictionary<DateTime, decimal>();
        foreach (var candle in candles)
        {
            clock.UtcNow = live.Timeframe.CloseTimeOf(candle.OpenTimeUtc);
            await cycle.RunAsync(live.Id, CancellationToken.None);
            liveEquity[clock.UtcNow] = live.Equity(new Price(candle.Close));
        }

        // Backtest over the same candles with the same settings.
        var template = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), Capital, null);
        var backtest = await new GetHistoricalBacktestQueryHandler(
                new FakeSimulationRepository(template),
                new FakeCandleFeed(candles, template.Timeframe, clock),
                clock,
                new SimulatedBroker(feeProvider),
                feeProvider,
                Options.Create(new BacktestReadinessOptions()))
            .HandleAsync(
                new GetHistoricalBacktestQuery(
                    template.Id,
                    FromUtc: FakeCandleFeed.Start,
                    ToUtc: clock.UtcNow,
                    OrderSizeFraction: Risk.OrderSizeFraction,
                    MaxExposureFraction: Risk.MaxExposureFraction,
                    StopLossPercent: Risk.StopLossPercent,
                    TakeProfitPercent: Risk.TakeProfitPercent,
                    MinOrderNotional: Risk.MinOrderNotional,
                    HistoryCandles: Strategy.HistoryCandles,
                    MaxCurvePoints: 1000),
                CancellationToken.None);

        var liveBuys = store.Trades.Count(x => x.Type == TradeType.Buy);
        var liveSells = store.Trades.Count(x => x.Type == TradeType.Sell);

        Assert.True(liveBuys > 2 && liveSells > 2, "the history should make the strategy trade several times");
        Assert.Equal(liveBuys, backtest.ExecutedBuys);
        Assert.Equal(liveSells, backtest.ExecutedSells);
        Assert.Equal(live.FeesPaid, backtest.TotalFeesPaid);
        Assert.Equal(live.OpenQuantity, backtest.OpenPositionAmount);
        Assert.Equal(live.LiquidationValue(new Price(closes[^1]), Fees), backtest.FinalEquity);

        // Not only the end result: the value after every evaluated candle matches.
        Assert.Equal(backtest.TotalCandles, backtest.EquityCurve.Count);
        Assert.All(backtest.EquityCurve, point => Assert.Equal(liveEquity[point.Timestamp], point.Equity));
    }

    [Theory]
    [InlineData(false)]   // the klines endpoint answers with an error
    [InlineData(true)]    // the klines request times out (HttpClient reports it as TaskCanceledException)
    public async Task When_candles_cannot_be_loaded_the_stops_still_run_and_the_error_is_reported(bool timeout)
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), Capital, null);
        simulation.MarkRunning();
        simulation.Buy(new Price(100m), 1_000m, FeeSchedule.None, FakeCandleFeed.Start);
        var clock = new FakeClock(FakeCandleFeed.Start.AddHours(1));
        var store = new InMemoryStore();
        var cycle = new LiveTradingCycle(
            new FakeSimulationRepository(simulation),
            store, store, store, store, store,
            new CandlesDownFeed(price: 90m, timeout),
            clock,
            new TradingCycleEngine(new SimulatedBroker(new FixedFeeScheduleProvider(FeeSchedule.None))),
            new IndicatorScoreStrategy(Strategy.ToStrategySettings()),
            Options.Create(new RiskOptions { StopLossPercent = 0.05m, TakeProfitPercent = 0.10m }),
            Options.Create(Strategy));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => cycle.RunAsync(simulation.Id, CancellationToken.None));

        Assert.IsType(timeout ? typeof(TaskCanceledException) : typeof(HttpRequestException), error.InnerException);
        Assert.Empty(simulation.OpenPositions);
        Assert.Equal(TradeType.Sell, Assert.Single(store.Trades).Type);
        Assert.Contains("Stop-loss", Assert.Single(store.Signals).Reason);
        Assert.Equal(1, store.Saves);
    }

    /// <summary>Price available, candle history failing (e.g. the klines endpoint is down).</summary>
    private sealed class CandlesDownFeed(decimal price, bool timeout) : Abstractions.MarketData.ICandleFeed
    {
        public Task<IReadOnlyList<Candle>> GetRecentClosedCandlesAsync(
            TradingPair pair, Timeframe timeframe, int count, DateTime nowUtc, CancellationToken cancellationToken) =>
            throw Failure();

        public Task<IReadOnlyList<Candle>> GetClosedCandlesAsync(
            TradingPair pair, Timeframe timeframe, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, CancellationToken cancellationToken) =>
            throw Failure();

        public Task<decimal> GetLatestPriceAsync(TradingPair pair, CancellationToken cancellationToken) =>
            Task.FromResult(price);

        private Exception Failure() => timeout
            ? new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.")
            : new HttpRequestException("klines unavailable");
    }

    [Fact]
    public async Task Live_cycle_persists_decisions_and_closed_candles_once()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), Capital, null);
        simulation.MarkRunning();
        var candles = FakeCandleFeed.FromCloses(Wave(80), simulation.Timeframe);
        var clock = new FakeClock(simulation.Timeframe.CloseTimeOf(candles[^1].OpenTimeUtc));
        var store = new InMemoryStore();
        var cycle = new LiveTradingCycle(
            new FakeSimulationRepository(simulation),
            store, store, store, store, store,
            new FakeCandleFeed(candles, simulation.Timeframe, clock),
            clock,
            new TradingCycleEngine(new SimulatedBroker(new FixedFeeScheduleProvider(Fees))),
            new IndicatorScoreStrategy(Strategy.ToStrategySettings()),
            Options.Create(Risk),
            Options.Create(Strategy));

        // Several ticks inside the same candle: one decision, candles stored once.
        await cycle.RunAsync(simulation.Id, CancellationToken.None);
        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        await cycle.RunAsync(simulation.Id, CancellationToken.None);
        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        await cycle.RunAsync(simulation.Id, CancellationToken.None);

        Assert.Single(store.Signals);
        Assert.Equal(Strategy.HistoryCandles, store.Candles.Count);
        Assert.Equal(store.Candles.Count, store.Candles.Select(x => x.Timestamp).Distinct().Count());
        Assert.Equal(3, store.Saves);
    }
}
