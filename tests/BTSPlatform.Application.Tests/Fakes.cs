using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Time;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Tests;

internal sealed class FakeSimulationRepository(TradingSimulation simulation) : ITradingSimulationRepository
{
    public Task<TradingSimulation?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(id == simulation.Id ? simulation : null);

    public Task<TradingSimulation?> GetForTradingAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(id == simulation.Id ? simulation : null);

    public Task<TradingSimulation?> GetWithPositionsAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(id == simulation.Id ? simulation : null);

    public Task AddAsync(TradingSimulation s, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<TradingSimulation?> GetTrackedByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyCollection<TradingSimulation>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyCollection<Guid>> ListIdsByStatusAsync(SimulationStatus status, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal sealed class FakeClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
}

/// <summary>
/// Serves a fixed candle history like a real feed would at the clock's current time: only candles
/// already closed are returned, and the latest price is the close of the last closed candle.
/// </summary>
internal sealed class FakeCandleFeed(IReadOnlyList<Candle> candles, Timeframe timeframe, IClock clock) : ICandleFeed
{
    public static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Flat candles (open = high = low = close) every <paramref name="timeframe"/>, from <see cref="Start"/>.</summary>
    public static IReadOnlyList<Candle> FromCloses(IReadOnlyList<decimal> closes, Timeframe timeframe) =>
        closes.Select((close, i) => new Candle(Start + timeframe.Duration * i, close, close, close, close, 1m)).ToArray();

    public Task<IReadOnlyList<Candle>> GetRecentClosedCandlesAsync(
        TradingPair pair, Timeframe tf, int count, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Candle>>(Closed(nowUtc).TakeLast(count).ToArray());

    public Task<IReadOnlyList<Candle>> GetClosedCandlesAsync(
        TradingPair pair, Timeframe tf, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Candle>>(
            Closed(nowUtc).Where(x => x.OpenTimeUtc >= fromUtc && x.OpenTimeUtc <= toUtc).ToArray());

    public Task<decimal> GetLatestPriceAsync(TradingPair pair, CancellationToken cancellationToken) =>
        Task.FromResult(Closed(clock.UtcNow).Last().Close);

    private IEnumerable<Candle> Closed(DateTime nowUtc) =>
        candles.Where(x => timeframe.CloseTimeOf(x.OpenTimeUtc) <= nowUtc);
}

/// <summary>Latest price only (portfolio valuation).</summary>
/// <summary>Only the live price: for code that values a portfolio, not for candle history.</summary>
internal sealed class FakePriceFeed(decimal price) : ICandleFeed
{
    public Task<decimal> GetLatestPriceAsync(TradingPair pair, CancellationToken cancellationToken) =>
        Task.FromResult(price);

    public Task<IReadOnlyList<Candle>> GetRecentClosedCandlesAsync(
        TradingPair pair, Timeframe timeframe, int count, DateTime nowUtc, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Candle>> GetClosedCandlesAsync(
        TradingPair pair, Timeframe timeframe, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class FixedFeeScheduleProvider(FeeSchedule fees) : IFeeScheduleProvider
{
    public Task<FeeSchedule> GetForAsync(TradingSimulation simulation, CancellationToken cancellationToken) =>
        Task.FromResult(fees);
}

/// <summary>In-memory persistence for the live cycle: records what would be saved.</summary>
internal sealed class InMemoryStore :
    ITradeRepository, IPositionRepository, ISignalRepository, IMarketDataRepository, IUnitOfWork
{
    public List<Trade> Trades { get; } = [];
    public List<Position> Positions { get; } = [];
    public List<Signal> Signals { get; } = [];
    public List<MarketData> Candles { get; } = [];
    public int Saves { get; private set; }

    public Task AddAsync(Trade trade, CancellationToken cancellationToken)
    {
        Trades.Add(trade);
        return Task.CompletedTask;
    }

    public Task AddAsync(Position position, CancellationToken cancellationToken)
    {
        Positions.Add(position);
        return Task.CompletedTask;
    }

    public Task AddAsync(Signal signal, CancellationToken cancellationToken)
    {
        Signals.Add(signal);
        return Task.CompletedTask;
    }

    public Task AddRangeAsync(IEnumerable<MarketData> data, CancellationToken cancellationToken)
    {
        Candles.AddRange(data);
        return Task.CompletedTask;
    }

    public Task<DateTime?> GetLatestTimestampAsync(Guid simulationId, CancellationToken cancellationToken) =>
        Task.FromResult(Candles.Count == 0 ? (DateTime?)null : Candles.Max(x => x.Timestamp));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        return Task.CompletedTask;
    }

    public Task<Trade?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<IReadOnlyCollection<Trade>> ITradeRepository.ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyCollection<Position>> ListOpenBySimulationAsync(Guid simulationId, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<IReadOnlyCollection<Position>> IPositionRepository.ListBySimulationAsync(Guid simulationId, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<IReadOnlyCollection<Signal>> ISignalRepository.ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<IReadOnlyCollection<MarketData>> IMarketDataRepository.ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
}
