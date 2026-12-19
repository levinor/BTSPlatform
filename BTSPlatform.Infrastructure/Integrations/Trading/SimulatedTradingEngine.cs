using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

public sealed class SimulatedTradingEngine : ITradingEngine
{
    private readonly ITradingDecisionEngine _tradingDecisionEngine;
    private readonly ITradeExecutionGateway _tradeExecutionGateway;
    private readonly ISignalRepository _signalRepository;
    private readonly IMarketDataRepository _marketDataRepository;
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TradingDecisionOptions _options;

    public SimulatedTradingEngine(
        ITradingDecisionEngine tradingDecisionEngine,
        ITradeExecutionGateway tradeExecutionGateway,
        ISignalRepository signalRepository,
        IMarketDataRepository marketDataRepository,
        IMarketDataProvider marketDataProvider,
        IUnitOfWork unitOfWork,
        IOptions<TradingDecisionOptions> options)
    {
        _tradingDecisionEngine = tradingDecisionEngine;
        _tradeExecutionGateway = tradeExecutionGateway;
        _signalRepository = signalRepository;
        _marketDataRepository = marketDataRepository;
        _marketDataProvider = marketDataProvider;
        _unitOfWork = unitOfWork;
        _options = options.Value;
    }

    public async Task StartAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        simulation.MarkRunning();

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task ExecuteCycleAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        if (simulation.Status != SimulationStatus.Running)
        {
            return;
        }

        var signal = await _tradingDecisionEngine.GenerateSignalAsync(simulation, cancellationToken);
        await _signalRepository.AddAsync(signal, cancellationToken);
        await _tradeExecutionGateway.ExecuteAsync(simulation, signal, cancellationToken);

        await PersistNewMarketDataAsync(simulation, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task PersistNewMarketDataAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var latestTimestamp = await _marketDataRepository.GetLatestTimestampAsync(simulation.Id, cancellationToken);
        var fromUtc = latestTimestamp is DateTime latest
            ? latest.AddMinutes(-30)
            : now.AddDays(-_options.LookbackDays);

        var marketData = await _marketDataProvider.GetHistoricalOhlcAsync(
            simulation.Id,
            simulation.Pair.ToString(),
            fromUtc,
            now,
            cancellationToken);

        var newPoints = latestTimestamp is DateTime latestPersisted
            ? marketData.Where(x => x.Timestamp > latestPersisted).ToArray()
            : marketData.OrderBy(x => x.Timestamp).ToArray();

        var deduplicatedNewPoints = newPoints
            .GroupBy(x => x.Timestamp)
            .Select(g => g.First())
            .OrderBy(x => x.Timestamp)
            .ToArray();

        if (deduplicatedNewPoints.Length == 0)
        {
            var latestPrice = await _marketDataProvider.GetLatestPriceAsync(simulation.Pair.ToString(), cancellationToken);
            var snapshotTimestamp = latestTimestamp is DateTime latestSnapshot && latestSnapshot >= now
                ? latestSnapshot.AddMilliseconds(1)
                : now;

            var snapshot = BTSPlatform.Domain.Entities.MarketData.Create(
                simulation.Id,
                snapshotTimestamp,
                new Domain.ValueObjects.Price(latestPrice),
                new Domain.ValueObjects.Price(latestPrice),
                new Domain.ValueObjects.Price(latestPrice),
                new Domain.ValueObjects.Price(latestPrice),
                0m);

            await _marketDataRepository.AddRangeAsync([snapshot], cancellationToken);
            return;
        }

        await _marketDataRepository.AddRangeAsync(deduplicatedNewPoints, cancellationToken);
    }
}