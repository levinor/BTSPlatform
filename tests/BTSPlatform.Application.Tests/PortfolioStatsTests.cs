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

    private static CalculatePortfolioStatsQueryHandler Handler(TradingSimulation simulation, IMarketDataProvider market) =>
        new(new FakeSimulationRepository(simulation), new InMemoryPositions(simulation), market);

    [Fact]
    public async Task Roi_is_measured_on_initial_capital_and_pnl_adds_up()
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), 10_000m, null);
        simulation.MarkRunning();
        simulation.Buy(new Price(100m), 1_001m, Fees, Now);
        simulation.CloseAllPositions(new Price(110m), Fees, Now);   // realized gain
        simulation.Buy(new Price(110m), 2_000m, Fees, Now);         // still open

        var stats = await Handler(simulation, new FakeMarketDataProvider([120m]))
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

    private sealed class InMemoryPositions(TradingSimulation simulation) : IPositionRepository
    {
        public Task<IReadOnlyCollection<Position>> ListBySimulationAsync(Guid simulationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<Position>>(simulation.Positions.ToArray());

        public Task AddAsync(Position position, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<Position>> ListOpenBySimulationAsync(Guid simulationId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class BrokenMarket : IMarketDataProvider
    {
        public Task<decimal> GetLatestPriceAsync(string symbol, CancellationToken cancellationToken) =>
            throw new HttpRequestException("market data is down");

        public Task<IReadOnlyCollection<MarketData>> GetHistoricalOhlcAsync(
            Guid tradingSimulationId, string symbol, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
            throw new HttpRequestException("market data is down");
    }
}
