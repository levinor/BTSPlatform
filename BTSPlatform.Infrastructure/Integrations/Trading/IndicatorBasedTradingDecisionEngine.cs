using BTSPlatform.Application.Abstractions.MachineLearning;
using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Infrastructure.Configuration;
using BTSPlatform.Infrastructure.Integrations.Trading.Indicators;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

public sealed class IndicatorBasedTradingDecisionEngine : ITradingDecisionEngine
{
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly IMachineLearningSignalProvider _machineLearningSignalProvider;
    private readonly IPredictionRepository _predictionRepository;
    private readonly IPositionRepository _positionRepository;
    private readonly TradingDecisionOptions _options;

    public IndicatorBasedTradingDecisionEngine(
        IMarketDataProvider marketDataProvider,
        IMachineLearningSignalProvider machineLearningSignalProvider,
        IPredictionRepository predictionRepository,
        IPositionRepository positionRepository,
        IOptions<TradingDecisionOptions> options)
    {
        _marketDataProvider = marketDataProvider;
        _machineLearningSignalProvider = machineLearningSignalProvider;
        _predictionRepository = predictionRepository;
        _positionRepository = positionRepository;
        _options = options.Value;
    }

    public async Task<Signal> GenerateSignalAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        var symbol = simulation.Pair.ToString();
        var currentPrice = await _marketDataProvider.GetLatestPriceAsync(symbol, cancellationToken);
        var now = DateTime.UtcNow;

        var history = await _marketDataProvider.GetHistoricalOhlcAsync(
            simulation.Id,
            symbol,
            now.AddDays(-_options.LookbackDays),
            now,
            cancellationToken);

        var closes = history
            .OrderBy(x => x.Timestamp)
            .Select(x => x.Close.Value)
            .ToList();

        if (closes.Count == 0 || closes[^1] != currentPrice)
        {
            closes.Add(currentPrice);
        }

        var openPositions = await _positionRepository.ListOpenBySimulationAsync(simulation.Id, cancellationToken);
        var openExposure = openPositions.Sum(x => x.Amount.Value);

        if (ApplyRiskHardStops(simulation.Id, openPositions, currentPrice, out var riskSignal))
        {
            return riskSignal;
        }

        var minimumCandles = Math.Max(_options.EmaSlowPeriod + _options.MacdSignalPeriod, _options.RsiPeriod + 1);
        if (closes.Count < minimumCandles)
        {
            return Signal.Create(simulation.Id, SignalType.Hold, "Insufficient historical candles for indicators.", now);
        }

        var rsi = TechnicalIndicators.CalculateRsi(closes, _options.RsiPeriod);
        var emaFast = TechnicalIndicators.CalculateEma(closes, _options.EmaFastPeriod);
        var emaSlow = TechnicalIndicators.CalculateEma(closes, _options.EmaSlowPeriod);
        var (macd, macdSignal, _) = TechnicalIndicators.CalculateMacd(closes, _options.EmaFastPeriod, _options.EmaSlowPeriod, _options.MacdSignalPeriod);

        var mlPrediction = await _machineLearningSignalProvider.GetPredictionAsync(symbol, cancellationToken);
        await _predictionRepository.AddAsync(
            Prediction.Create(simulation.Id, mlPrediction.Direction, mlPrediction.Confidence, now),
            cancellationToken);

        var mlDecision = mlPrediction.Label.Trim().ToUpperInvariant();
        var reasons = new List<string>();
        var score = 0;

        if (rsi <= _options.RsiOversold)
        {
            score += 1;
            reasons.Add($"RSI {rsi:F2} is oversold");
        }
        else if (rsi >= _options.RsiOverbought)
        {
            score -= 1;
            reasons.Add($"RSI {rsi:F2} is overbought");
        }

        if (emaFast > emaSlow)
        {
            score += 1;
            reasons.Add("EMA trend is bullish");
        }
        else if (emaFast < emaSlow)
        {
            score -= 1;
            reasons.Add("EMA trend is bearish");
        }

        if (macd > macdSignal)
        {
            score += 1;
            reasons.Add("MACD crossover is bullish");
        }
        else if (macd < macdSignal)
        {
            score -= 1;
            reasons.Add("MACD crossover is bearish");
        }

        if (mlDecision.Contains("BUY", StringComparison.Ordinal))
        {
            score += 1;
            reasons.Add("ML prediction suggests BUY");
        }
        else if (mlDecision.Contains("SELL", StringComparison.Ordinal))
        {
            score -= 1;
            reasons.Add("ML prediction suggests SELL");
        }
        else
        {
            reasons.Add("ML prediction suggests HOLD");
        }

        var signalType = SignalType.Hold;
        if (score >= _options.BuyScoreThreshold)
        {
            signalType = SignalType.Buy;
        }
        else if (score <= _options.SellScoreThreshold)
        {
            signalType = SignalType.Sell;
        }

        if (signalType == SignalType.Buy && openExposure + _options.DefaultOrderSize > _options.MaxPositionSize)
        {
            return Signal.Create(simulation.Id, SignalType.Hold, "Buy blocked by max position size rule.", now);
        }

        if (signalType == SignalType.Sell && openPositions.Count == 0)
        {
            return Signal.Create(simulation.Id, SignalType.Hold, "Sell blocked: no open position.", now);
        }

        var reason = reasons.Count == 0
            ? $"No strong consensus. Score={score}."
            : string.Join("; ", reasons) + $". Score={score}.";

        return Signal.Create(simulation.Id, signalType, reason, now);
    }

    private bool ApplyRiskHardStops(
        Guid simulationId,
        IReadOnlyCollection<Position> openPositions,
        decimal currentPrice,
        out Signal signal)
    {
        signal = null!;

        if (openPositions.Count == 0)
        {
            return false;
        }

        var weightedOpenNotional = openPositions.Sum(x => x.OpenPrice.Value * x.Amount.Value);
        var totalAmount = openPositions.Sum(x => x.Amount.Value);
        if (totalAmount <= 0)
        {
            return false;
        }

        var averageOpenPrice = weightedOpenNotional / totalAmount;
        var stopLossPrice = averageOpenPrice * (1 - _options.StopLossPercent);
        var takeProfitPrice = averageOpenPrice * (1 + _options.TakeProfitPercent);
        var now = DateTime.UtcNow;

        if (currentPrice <= stopLossPrice)
        {
            signal = Signal.Create(simulationId, SignalType.Sell, "Stop-loss threshold reached.", now);
            return true;
        }

        if (currentPrice >= takeProfitPrice)
        {
            signal = Signal.Create(simulationId, SignalType.Sell, "Take-profit threshold reached.", now);
            return true;
        }

        return false;
    }
}