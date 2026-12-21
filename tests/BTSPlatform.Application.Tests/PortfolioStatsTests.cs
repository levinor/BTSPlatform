using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.UseCases.Queries.CalculatePortfolioStats;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Tests;

public sealed class PortfolioStatsTests
{
    private static readonly FeeSchedule Fees = new(0.001m, 0m);
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private static CalculatePortfolioStatsQueryHandler Handler(TradingSimulation simulation, ICandleFeed market) =>
        new(new FakeSimulationRepository(simulation), market);

    [Fact]
    public async Task Roi_is_measured_on_initial_capital_and_pnl_adds_up()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        simulation.Buy(new Price(100m), 1_001m, Fees, Now);
        simulation.CloseAllPositions(new Price(110m), Fees, Now);   // realized gain
        simulation.Buy(new Price(110m), 2_000m, Fees, Now);         // still open

        var stats = await Handler(simulation, new FakePriceFeed(120m))
            .HandleAsync(new CalculatePortfolioStatsQuery(simulation.Id, null), CancellationToken.None);

        var expectedEquity = simulation.Equity(new Price(120m));
        Assert.Equal(120m, stats.MarketPrice);
        Assert.Equal(expectedEquity, stats.Equity);
        Assert.Equal(expectedEquity - 10_000m, stats.TotalPnl);
        Assert.Equal(stats.TotalPnl, stats.RealizedPnl + stats.UnrealizedPnl);
        Assert.Equal(stats.TotalPnl / 10_000m, stats.Roi);
        Assert.Equal(simulation.FeesPaid, stats.FeesPaid);
        Assert.Equal(1, stats.OpenPositions);
        Assert.Equal(1, stats.ClosedPositions);
    }

    [Fact]
    public async Task Flat_account_does_not_need_market_data()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);

        var stats = await Handler(simulation, new BrokenMarket())
            .HandleAsync(new CalculatePortfolioStatsQuery(simulation.Id, null), CancellationToken.None);

        Assert.Equal(10_000m, stats.Equity);
        Assert.Equal(0m, stats.Roi);
    }

    [Fact]
    public async Task Unknown_simulation_is_reported_as_not_found()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Handler(simulation, new BrokenMarket())
            .HandleAsync(new CalculatePortfolioStatsQuery(Guid.NewGuid(), null), CancellationToken.None));
    }

    [Fact]
    public async Task An_explicit_market_price_overrides_the_feed()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        simulation.Buy(new Price(100m), 1_001m, Fees, Now);

        var stats = await Handler(simulation, new BrokenMarket())
            .HandleAsync(new CalculatePortfolioStatsQuery(simulation.Id, 150m), CancellationToken.None);

        Assert.Equal(150m, stats.MarketPrice);
        Assert.Equal(simulation.Equity(new Price(150m)), stats.Equity);
    }

    private sealed class BrokenMarket : ICandleFeed
    {
        public Task<decimal> GetLatestPriceAsync(TradingPair pair, CancellationToken cancellationToken) =>
            throw new HttpRequestException("market data is down");

        public Task<IReadOnlyList<Candle>> GetRecentClosedCandlesAsync(
            TradingPair pair, Timeframe timeframe, int count, DateTime nowUtc, CancellationToken cancellationToken) =>
            throw new HttpRequestException("market data is down");

        public Task<IReadOnlyList<Candle>> GetClosedCandlesAsync(
            TradingPair pair, Timeframe timeframe, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, CancellationToken cancellationToken) =>
            throw new HttpRequestException("market data is down");
    }
}
