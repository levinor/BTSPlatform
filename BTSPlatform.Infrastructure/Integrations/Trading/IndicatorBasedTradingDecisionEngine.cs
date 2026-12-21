using BTSPlatform.Application.Abstractions.MachineLearning;
using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Indicators;
using BTSPlatform.Domain.Services;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.Trading;

/// <summary>
/// Generates a BUY/SELL/HOLD signal. The simulation must be loaded with its open positions
/// (<see cref="ITradingSimulationRepository.GetForTradingAsync"/>).
/// </summary>
public sealed class IndicatorBasedTradingDecisionEngine : ITradingDecisionEngine
{
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly IMachineLearningSignalProvider _machineLearningSignalProvider;
    private readonly IPredictionRepository _predictionRepository;
    private readonly TradingDecisionOptions _options;
    private readonly RiskLimits _riskLimits;

    public IndicatorBasedTradingDecisionEngine(
        IMarketDataProvider marketDataProvider,
        IMachineLearningSignalProvider machineLearningSignalProvider,
        IPredictionRepository predictionRepository,
        IOptions<TradingDecisionOptions> options,
        IOptions<RiskOptions> riskOptions)
    {
        _marketDataProvider = marketDataProvider;
        _machineLearningSignalProvider = machineLearningSignalProvider;
        _predictionRepository = predictionRepository;
        _options = options.Value;
        _riskLimits = riskOptions.Value.ToRiskLimits();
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

        var marketPrice = new Price(currentPrice);
        var protectiveExit = RiskPolicy.EvaluateProtectiveExit(simulation, marketPrice, _riskLimits);
        if (protectiveExit != ProtectiveExit.None)
        {
            var exitReason = protectiveExit == ProtectiveExit.StopLoss
                ? "Stop-loss threshold reached."
                : "Take-profit threshold reached.";
            return Signal.Create(simulation.Id, SignalType.Sell, exitReason, now);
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

        if (signalType == SignalType.Buy && !simulation.CanBuyAt(now, _riskLimits.BuyCooldown))
        {
            return Signal.Create(simulation.Id, SignalType.Hold, "Buy blocked: one buy per candle (cooldown active).", now);
        }

        if (signalType == SignalType.Buy && RiskPolicy.CalculateBuyBudget(simulation, marketPrice, _riskLimits) <= 0)
        {
            return Signal.Create(simulation.Id, SignalType.Hold, "Buy blocked: no cash available or max exposure reached.", now);
        }

        if (signalType == SignalType.Sell && simulation.OpenPositions.Count == 0)
        {
            return Signal.Create(simulation.Id, SignalType.Hold, "Sell blocked: no open position.", now);
        }

        var reason = reasons.Count == 0
            ? $"No strong consensus. Score={score}."
            : string.Join("; ", reasons) + $". Score={score}.";

        return Signal.Create(simulation.Id, signalType, reason, now);
    }
}