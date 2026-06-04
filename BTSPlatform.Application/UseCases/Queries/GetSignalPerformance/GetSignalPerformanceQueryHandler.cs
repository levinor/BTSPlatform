using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Enums;

namespace BTSPlatform.Application.UseCases.Queries.GetSignalPerformance;

public sealed class GetSignalPerformanceQueryHandler : IQueryHandler<GetSignalPerformanceQuery, SignalPerformanceDto>
{
    private readonly ISignalRepository _signalRepository;
    private readonly ITradingSimulationRepository _simulationRepository;
    private readonly IMarketDataProvider _marketDataProvider;

    public GetSignalPerformanceQueryHandler(
        ISignalRepository signalRepository,
        ITradingSimulationRepository simulationRepository,
        IMarketDataProvider marketDataProvider)
    {
        _signalRepository = signalRepository;
        _simulationRepository = simulationRepository;
        _marketDataProvider = marketDataProvider;
    }

    public async Task<SignalPerformanceDto> HandleAsync(GetSignalPerformanceQuery query, CancellationToken cancellationToken)
    {
        if (query.Limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.Limit), "Limit must be greater than zero.");
        }

        if (query.LookaheadMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.LookaheadMinutes), "LookaheadMinutes must be greater than zero.");
        }

        if (query.HoldTolerancePercent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.HoldTolerancePercent), "HoldTolerancePercent must be zero or greater.");
        }

        var simulation = await _simulationRepository.GetByIdAsync(query.TradingSimulationId, cancellationToken);
        if (simulation is null)
        {
            return new SignalPerformanceDto(
                query.TradingSimulationId,
                query.LookaheadMinutes,
                query.HoldTolerancePercent,
                0,
                0,
                0m,
                0,
                0,
                0m,
                0,
                0,
                0m,
                0,
                0,
                0m,
                0m);
        }

        var signals = await _signalRepository.ListBySimulationAsync(query.TradingSimulationId, query.Limit, cancellationToken);
        if (signals.Count == 0)
        {
            return new SignalPerformanceDto(
                query.TradingSimulationId,
                query.LookaheadMinutes,
                query.HoldTolerancePercent,
                0,
                0,
                0m,
                0,
                0,
                0m,
                0,
                0,
                0m,
                0,
                0,
                0m,
                0m);
        }

        var symbol = simulation.Pair.ToString();
        var correctSignals = 0;
        var buySignals = 0;
        var buyCorrect = 0;
        var sellSignals = 0;
        var sellCorrect = 0;
        var holdSignals = 0;
        var holdCorrect = 0;
        var moveSum = 0m;
        var evaluatedSignals = 0;

        foreach (var signal in signals)
        {
            var fromUtc = signal.Timestamp;
            var toUtc = signal.Timestamp.AddMinutes(query.LookaheadMinutes);
            var candles = await _marketDataProvider.GetHistoricalOhlcAsync(
                query.TradingSimulationId,
                symbol,
                fromUtc,
                toUtc,
                cancellationToken);

            var orderedCandles = candles.OrderBy(x => x.Timestamp).ToArray();
            if (orderedCandles.Length == 0)
            {
                continue;
            }

            var referencePrice = orderedCandles.First().Close.Value;
            var futurePrice = orderedCandles.Last().Close.Value;
            if (referencePrice <= 0)
            {
                continue;
            }

            var movePercent = (futurePrice - referencePrice) / referencePrice;
            moveSum += movePercent;
            evaluatedSignals++;

            var signalCorrect = signal.Type switch
            {
                SignalType.Buy => movePercent >= query.HoldTolerancePercent,
                SignalType.Sell => movePercent <= -query.HoldTolerancePercent,
                SignalType.Hold => Math.Abs(movePercent) < query.HoldTolerancePercent,
                _ => false
            };

            switch (signal.Type)
            {
                case SignalType.Buy:
                    buySignals++;
                    if (signalCorrect)
                    {
                        buyCorrect++;
                    }
                    break;
                case SignalType.Sell:
                    sellSignals++;
                    if (signalCorrect)
                    {
                        sellCorrect++;
                    }
                    break;
                case SignalType.Hold:
                    holdSignals++;
                    if (signalCorrect)
                    {
                        holdCorrect++;
                    }
                    break;
            }

            if (signalCorrect)
            {
                correctSignals++;
            }
        }

        return new SignalPerformanceDto(
            query.TradingSimulationId,
            query.LookaheadMinutes,
            query.HoldTolerancePercent,
            evaluatedSignals,
            correctSignals,
            evaluatedSignals == 0 ? 0m : (decimal)correctSignals / evaluatedSignals,
            buySignals,
            buyCorrect,
            buySignals == 0 ? 0m : (decimal)buyCorrect / buySignals,
            sellSignals,
            sellCorrect,
            sellSignals == 0 ? 0m : (decimal)sellCorrect / sellSignals,
            holdSignals,
            holdCorrect,
            holdSignals == 0 ? 0m : (decimal)holdCorrect / holdSignals,
            evaluatedSignals == 0 ? 0m : moveSum / evaluatedSignals);
    }
}