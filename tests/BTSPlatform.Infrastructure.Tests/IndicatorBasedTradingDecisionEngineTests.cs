using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using BTSPlatform.Infrastructure.Integrations.MachineLearning;
using BTSPlatform.Infrastructure.Integrations.Trading;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Tests;

/// <summary>
/// Risk rules applied by the live decision engine. The engine reads the wall clock, so trades are
/// stamped with DateTime.UtcNow here.
/// </summary>
public sealed class IndicatorBasedTradingDecisionEngineTests
{
    private static readonly FeeSchedule NoFees = FeeSchedule.None;

    private static IndicatorBasedTradingDecisionEngine Engine(decimal latestPrice, TradingDecisionOptions? strategy = null) =>
        new(
            new FlatMarket(latestPrice),
            new NoOpMachineLearningSignalProvider(),
            new IgnoredPredictions(),
            Options.Create(strategy ?? new TradingDecisionOptions()),
            Options.Create(new RiskOptions { StopLossPercent = 0.05m, TakeProfitPercent = 0.10m, BuyCooldownMinutes = 60 }));

    // Any score >= -3 is a BUY: isolates the risk rules from the indicators.
    private static readonly TradingDecisionOptions AlwaysBuy = new() { BuyScoreThreshold = -3, SellScoreThreshold = -4 };

    private static TradingSimulation RunningSimulation()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        return simulation;
    }

    [Theory]
    [InlineData(94, "Stop-loss threshold reached.")]
    [InlineData(111, "Take-profit threshold reached.")]
    public async Task Protective_exit_turns_into_a_sell_signal(int latestPrice, string reason)
    {
        var simulation = RunningSimulation();
        simulation.Buy(new Price(100m), 1_000m, NoFees, DateTime.UtcNow.AddHours(-2));

        var signal = await Engine(latestPrice).GenerateSignalAsync(simulation, CancellationToken.None);

        Assert.Equal(SignalType.Sell, signal.Type);
        Assert.Equal(reason, signal.Reason);
    }

    [Fact]
    public async Task Buy_signal_is_held_back_during_the_cooldown()
    {
        var simulation = RunningSimulation();
        simulation.Buy(new Price(100m), 1_000m, NoFees, DateTime.UtcNow);

        var signal = await Engine(100m, AlwaysBuy).GenerateSignalAsync(simulation, CancellationToken.None);

        Assert.Equal(SignalType.Hold, signal.Type);
        Assert.Contains("cooldown", signal.Reason);
    }

    [Fact]
    public async Task Buy_signal_passes_when_cooldown_is_over_and_cash_is_available()
    {
        var simulation = RunningSimulation();

        var signal = await Engine(100m, AlwaysBuy).GenerateSignalAsync(simulation, CancellationToken.None);

        Assert.Equal(SignalType.Buy, signal.Type);
    }

    [Fact]
    public async Task Buy_signal_is_held_back_without_cash()
    {
        var simulation = RunningSimulation();
        simulation.Buy(new Price(100m), 10_000m, NoFees, DateTime.UtcNow.AddHours(-2));  // fully invested

        var signal = await Engine(100m, AlwaysBuy).GenerateSignalAsync(simulation, CancellationToken.None);

        Assert.Equal(SignalType.Hold, signal.Type);
        Assert.Contains("no cash available", signal.Reason);
    }

    /// <summary>Hourly flat candles at the latest price, enough for every indicator.</summary>
    private sealed class FlatMarket(decimal price) : IMarketDataProvider
    {
        public Task<decimal> GetLatestPriceAsync(string symbol, CancellationToken cancellationToken) => Task.FromResult(price);

        public Task<IReadOnlyCollection<MarketData>> GetHistoricalOhlcAsync(
            Guid tradingSimulationId, string symbol, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
        {
            var p = new Price(price);
            IReadOnlyCollection<MarketData> candles = Enumerable.Range(0, 60)
                .Select(i => MarketData.Create(tradingSimulationId, toUtc.AddHours(i - 60), p, p, p, p, 1m))
                .ToArray();
            return Task.FromResult(candles);
        }
    }

    private sealed class IgnoredPredictions : IPredictionRepository
    {
        public Task AddAsync(Prediction prediction, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
