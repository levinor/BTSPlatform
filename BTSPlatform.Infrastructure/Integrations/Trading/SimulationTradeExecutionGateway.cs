using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

public sealed class SimulationTradeExecutionGateway : ITradeExecutionGateway
{
    private readonly ITradeRepository _tradeRepository;
    private readonly IPositionRepository _positionRepository;
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly SimulationModeOptions _options;

    public SimulationTradeExecutionGateway(
        ITradeRepository tradeRepository,
        IPositionRepository positionRepository,
        IMarketDataProvider marketDataProvider,
        IOptions<SimulationModeOptions> options)
    {
        _tradeRepository = tradeRepository;
        _positionRepository = positionRepository;
        _marketDataProvider = marketDataProvider;
        _options = options.Value;
    }

    public async Task ExecuteAsync(TradingSimulation simulation, Signal signal, CancellationToken cancellationToken)
    {
        if (signal.Type == SignalType.Hold)
        {
            return;
        }

        var executionTimeUtc = _options.FixedTimestampUtc is DateTime fixedTime
            ? DateTime.SpecifyKind(fixedTime, DateTimeKind.Utc)
            : DateTime.UtcNow;

        var executionPriceValue = _options.FixedExecutionPrice
            ?? await _marketDataProvider.GetLatestPriceAsync(simulation.Pair.ToString(), cancellationToken);

        if (executionPriceValue <= 0)
        {
            throw new InvalidOperationException("Execution price must be greater than zero.");
        }

        var executionPrice = new Price(executionPriceValue);

        if (signal.Type == SignalType.Buy)
        {
            await ExecuteBuyAsync(simulation, executionTimeUtc, executionPrice, cancellationToken);
            return;
        }

        await ExecuteSellAsync(simulation, executionTimeUtc, executionPrice, cancellationToken);
    }

    public async Task CloseOpenPositionsAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        var executionTimeUtc = _options.FixedTimestampUtc is DateTime fixedTime
            ? DateTime.SpecifyKind(fixedTime, DateTimeKind.Utc)
            : DateTime.UtcNow;

        var executionPriceValue = _options.FixedExecutionPrice
            ?? await _marketDataProvider.GetLatestPriceAsync(simulation.Pair.ToString(), cancellationToken);

        if (executionPriceValue <= 0)
        {
            throw new InvalidOperationException("Execution price must be greater than zero.");
        }

        await ExecuteSellAsync(simulation, executionTimeUtc, new Price(executionPriceValue), cancellationToken);
    }

    private async Task ExecuteBuyAsync(
        TradingSimulation simulation,
        DateTime executionTimeUtc,
        Price executionPrice,
        CancellationToken cancellationToken)
    {
        var openPositions = await _positionRepository.ListOpenBySimulationAsync(simulation.Id, cancellationToken);
        var openAmount = openPositions.Sum(x => x.Amount.Value);
        var remainingCapacity = _options.MaxPositionSize - openAmount;

        var orderSize = Math.Min(_options.DefaultOrderSize, remainingCapacity);
        if (orderSize <= 0)
        {
            return;
        }

        var amount = new TradeAmount(orderSize);

        var trade = Trade.Create(simulation.Id, TradeType.Buy, amount, executionPrice, executionTimeUtc);
        trade.Close();

        var position = Position.Open(simulation.Id, executionPrice, amount);

        await _tradeRepository.AddAsync(trade, cancellationToken);
        await _positionRepository.AddAsync(position, cancellationToken);
    }

    private async Task ExecuteSellAsync(
        TradingSimulation simulation,
        DateTime executionTimeUtc,
        Price executionPrice,
        CancellationToken cancellationToken)
    {
        decimal closedAmount = 0m;

        while (true)
        {
            var openPosition = await _positionRepository.GetOldestOpenBySimulationAsync(simulation.Id, cancellationToken);
            if (openPosition is null)
            {
                break;
            }

            openPosition.Close(executionPrice);
            closedAmount += openPosition.Amount.Value;
        }

        if (closedAmount <= 0)
        {
            return;
        }

        var trade = Trade.Create(
            simulation.Id,
            TradeType.Sell,
            new TradeAmount(closedAmount),
            executionPrice,
            executionTimeUtc);

        trade.Close();
        await _tradeRepository.AddAsync(trade, cancellationToken);
    }
}