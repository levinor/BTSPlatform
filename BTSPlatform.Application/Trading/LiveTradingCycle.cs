using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Time;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Trading;

/// <summary>Runs one live (paper) trading cycle for a simulation.</summary>
public interface ILiveTradingCycle
{
    Task RunAsync(Guid simulationId, CancellationToken cancellationToken);
}

/// <summary>
/// Live adapter around <see cref="TradingCycleEngine"/>: loads the simulation, reads the clock and the
/// candle feed, runs the shared cycle and persists what it did. Called by the background runner on
/// every tick: stops are checked on each tick, the strategy decides once per closed candle.
/// </summary>
public sealed class LiveTradingCycle : ILiveTradingCycle
{
    private readonly ITradingSimulationRepository _simulationRepository;
    private readonly ITradeRepository _tradeRepository;
    private readonly IPositionRepository _positionRepository;
    private readonly ISignalRepository _signalRepository;
    private readonly IMarketDataRepository _marketDataRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICandleFeed _candleFeed;
    private readonly IClock _clock;
    private readonly TradingCycleEngine _engine;
    private readonly IStrategy _strategy;
    private readonly RiskLimits _riskLimits;
    private readonly int _historyCandles;
    private readonly TimeSpan _maxDecisionDelay;

    public LiveTradingCycle(
        ITradingSimulationRepository simulationRepository,
        ITradeRepository tradeRepository,
        IPositionRepository positionRepository,
        ISignalRepository signalRepository,
        IMarketDataRepository marketDataRepository,
        IUnitOfWork unitOfWork,
        ICandleFeed candleFeed,
        IClock clock,
        TradingCycleEngine engine,
        IStrategy strategy,
        IOptions<RiskOptions> riskOptions,
        IOptions<TradingDecisionOptions> strategyOptions)
    {
        _simulationRepository = simulationRepository;
        _tradeRepository = tradeRepository;
        _positionRepository = positionRepository;
        _signalRepository = signalRepository;
        _marketDataRepository = marketDataRepository;
        _unitOfWork = unitOfWork;
        _candleFeed = candleFeed;
        _clock = clock;
        _engine = engine;
        _strategy = strategy;
        _riskLimits = riskOptions.Value.ToRiskLimits();
        _historyCandles = strategyOptions.Value.HistoryCandles;
        _maxDecisionDelay = TimeSpan.FromMinutes(strategyOptions.Value.MaxDecisionDelayMinutes);
    }

    public async Task RunAsync(Guid simulationId, CancellationToken cancellationToken)
    {
        var simulation = await _simulationRepository.GetForTradingAsync(simulationId, cancellationToken);
        if (simulation is null || simulation.Status != Domain.Enums.SimulationStatus.Running)
        {
            return;
        }

        var now = _clock.UtcNow;
        var price = await _candleFeed.GetLatestPriceAsync(simulation.Pair, cancellationToken);

        IReadOnlyList<Candle> candles;
        Exception? candleError = null;
        try
        {
            candles = await _candleFeed.GetRecentClosedCandlesAsync(
                simulation.Pair, simulation.Timeframe, _historyCandles, now, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Without candles there is no decision, but the stops must still protect the position.
            // An HTTP timeout surfaces as TaskCanceledException: only the runner's own cancellation stops here.
            candles = [];
            candleError = ex;
        }

        var outcome = await _engine.RunAsync(
            simulation,
            new CycleContext(_strategy, _riskLimits, candles, MarketMove.AtPrice(price), now, _maxDecisionDelay),
            cancellationToken);

        foreach (var trade in outcome.Trades)
        {
            await _tradeRepository.AddAsync(trade, cancellationToken);
        }

        foreach (var position in outcome.Positions)
        {
            await _positionRepository.AddAsync(position, cancellationToken);
        }

        foreach (var signal in outcome.Signals)
        {
            await _signalRepository.AddAsync(signal, cancellationToken);
        }

        await StoreNewCandlesAsync(simulation, candles, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (candleError is not null)
        {
            throw new InvalidOperationException(
                $"Candles for simulation {simulation.Id} could not be loaded; only the stops were checked.",
                candleError);
        }
    }

    /// <summary>
    /// Keeps the simulation's chart history (closed candles only, so a stored candle never changes).
    /// Replaced by a shared candle store in Phase 1.B.
    /// </summary>
    private async Task StoreNewCandlesAsync(
        TradingSimulation simulation,
        IReadOnlyList<Candle> candles,
        CancellationToken cancellationToken)
    {
        var latestStored = await _marketDataRepository.GetLatestTimestampAsync(simulation.Id, cancellationToken);
        var newCandles = candles
            .Where(x => latestStored is not DateTime latest || x.OpenTimeUtc > latest)
            .Select(x => MarketData.Create(
                simulation.Id,
                x.OpenTimeUtc,
                new Price(x.Open),
                new Price(x.Close),
                new Price(x.High),
                new Price(x.Low),
                x.Volume))
            .ToArray();

        if (newCandles.Length > 0)
        {
            await _marketDataRepository.AddRangeAsync(newCandles, cancellationToken);
        }
    }
}
