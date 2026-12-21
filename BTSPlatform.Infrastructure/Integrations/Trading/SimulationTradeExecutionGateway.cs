using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Services;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

/// <summary>
/// Paper execution: fills at the latest market price through the <see cref="TradingSimulation"/> aggregate,
/// which applies fees and cash rules. The simulation must be loaded with its open positions
/// (<see cref="ITradingSimulationRepository.GetForTradingAsync"/>).
/// </summary>
public sealed class SimulationTradeExecutionGateway : ITradeExecutionGateway
{
    private readonly ITradeRepository _tradeRepository;
    private readonly IPositionRepository _positionRepository;
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly IFeeScheduleProvider _feeScheduleProvider;
    private readonly RiskLimits _riskLimits;
    private readonly SimulationModeOptions _options;

    public SimulationTradeExecutionGateway(
        ITradeRepository tradeRepository,
        IPositionRepository positionRepository,
        IMarketDataProvider marketDataProvider,
        IFeeScheduleProvider feeScheduleProvider,
        IOptions<RiskOptions> riskOptions,
        IOptions<SimulationModeOptions> options)
    {
        _tradeRepository = tradeRepository;
        _positionRepository = positionRepository;
        _marketDataProvider = marketDataProvider;
        _feeScheduleProvider = feeScheduleProvider;
        _riskLimits = riskOptions.Value.ToRiskLimits();
        _options = options.Value;
    }

    public async Task ExecuteAsync(TradingSimulation simulation, Signal signal, CancellationToken cancellationToken)
    {
        if (signal.Type == SignalType.Hold)
        {
            return;
        }

        if (signal.Type == SignalType.Buy)
        {
            await ExecuteBuyAsync(simulation, cancellationToken);
            return;
        }

        await CloseOpenPositionsAsync(simulation, cancellationToken);
    }

    public async Task CloseOpenPositionsAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        if (simulation.OpenPositions.Count == 0)
        {
            return;
        }

        var price = await GetExecutionPriceAsync(simulation, cancellationToken);
        var fees = await _feeScheduleProvider.GetForAsync(simulation, cancellationToken);

        var trade = simulation.CloseAllPositions(price, fees, GetExecutionTimeUtc());
        if (trade is not null)
        {
            await _tradeRepository.AddAsync(trade, cancellationToken);
        }
    }

    private async Task ExecuteBuyAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        var now = GetExecutionTimeUtc();
        if (!simulation.CanBuyAt(now, _riskLimits.BuyCooldown))
        {
            return;
        }

        var price = await GetExecutionPriceAsync(simulation, cancellationToken);
        var budget = RiskPolicy.CalculateBuyBudget(simulation, price, _riskLimits);
        if (budget <= 0)
        {
            return;
        }

        var fees = await _feeScheduleProvider.GetForAsync(simulation, cancellationToken);
        var result = simulation.Buy(price, budget, fees, now, _riskLimits.MinOrderNotional);
        if (result is null)
        {
            return;
        }

        await _tradeRepository.AddAsync(result.Trade, cancellationToken);
        await _positionRepository.AddAsync(result.Position, cancellationToken);
    }

    private async Task<Price> GetExecutionPriceAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        var value = _options.FixedExecutionPrice
            ?? await _marketDataProvider.GetLatestPriceAsync(simulation.Pair.ToString(), cancellationToken);

        return value > 0
            ? new Price(value)
            : throw new InvalidOperationException("Execution price must be greater than zero.");
    }

    private DateTime GetExecutionTimeUtc() =>
        _options.FixedTimestampUtc is DateTime fixedTime
            ? DateTime.SpecifyKind(fixedTime, DateTimeKind.Utc)
            : DateTime.UtcNow;
}
