using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Tests;

internal sealed class FakeSimulationRepository(TradingSimulation simulation) : ITradingSimulationRepository
{
    public Task<TradingSimulation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(id == simulation.Id ? simulation : null);

    public Task AddAsync(TradingSimulation s, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<TradingSimulation?> GetTrackedByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<TradingSimulation?> GetForTradingAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<TradingSimulation?> GetWithPositionsAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(id == simulation.Id ? simulation : null);
    public Task<IReadOnlyCollection<TradingSimulation>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyCollection<Guid>> ListIdsByStatusAsync(SimulationStatus status, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Serves a fixed series of hourly candles, whatever range is requested.</summary>
internal sealed class FakeMarketDataProvider : IMarketDataProvider
{
    private readonly IReadOnlyList<decimal> _closes;
    public static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public FakeMarketDataProvider(IReadOnlyList<decimal> closes) => _closes = closes;

    public Task<decimal> GetLatestPriceAsync(string symbol, CancellationToken cancellationToken) =>
        Task.FromResult(_closes[^1]);

    public Task<IReadOnlyCollection<MarketData>> GetHistoricalOhlcAsync(
        Guid tradingSimulationId, string symbol, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<MarketData> candles = _closes
            .Select((close, i) =>
            {
                var price = new Price(close);
                return MarketData.Create(tradingSimulationId, Start.AddHours(i), price, price, price, price, 1m);
            })
            .ToArray();
        return Task.FromResult(candles);
    }
}

internal sealed class FixedFeeScheduleProvider(FeeSchedule fees) : IFeeScheduleProvider
{
    public Task<FeeSchedule> GetForAsync(TradingSimulation simulation, CancellationToken cancellationToken) =>
        Task.FromResult(fees);
}
