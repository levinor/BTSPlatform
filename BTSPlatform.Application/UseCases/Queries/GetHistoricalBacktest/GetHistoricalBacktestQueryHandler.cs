using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;

public sealed class GetHistoricalBacktestQueryHandler : IQueryHandler<GetHistoricalBacktestQuery, HistoricalBacktestDto>
{
    private readonly ITradingSimulationRepository _simulationRepository;
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly BacktestReadinessOptions _readinessOptions;

    public GetHistoricalBacktestQueryHandler(
        ITradingSimulationRepository simulationRepository,
        IMarketDataProvider marketDataProvider,
        IOptions<BacktestReadinessOptions> readinessOptions)
    {
        _simulationRepository = simulationRepository;
        _marketDataProvider = marketDataProvider;
        _readinessOptions = readinessOptions.Value;
    }

    public async Task<HistoricalBacktestDto> HandleAsync(GetHistoricalBacktestQuery query, CancellationToken cancellationToken)
    {
        Validate(query);

        var simulation = await _simulationRepository.GetByIdAsync(query.TradingSimulationId, cancellationToken);
        if (simulation is null)
        {
            return Empty(query.TradingSimulationId, query.FromUtc, query.ToUtc, options: _readinessOptions);
        }

        var toUtc = DateTime.SpecifyKind(query.ToUtc ?? DateTime.UtcNow, DateTimeKind.Utc);
        var fromUtc = DateTime.SpecifyKind(query.FromUtc ?? toUtc.AddDays(-30), DateTimeKind.Utc);

        if (fromUtc >= toUtc)
        {
            throw new ArgumentException("FromUtc must be earlier than ToUtc.", nameof(query.FromUtc));
        }

        var candles = (await _marketDataProvider.GetHistoricalOhlcAsync(
                simulation.Id,
                simulation.Pair.ToString(),
                fromUtc,
                toUtc,
                cancellationToken))
            .OrderBy(x => x.Timestamp)
            .ToArray();

        if (candles.Length < query.EmaSlowPeriod + query.MacdSignalPeriod + 2)
        {
            return Empty(simulation.Id, fromUtc, toUtc, candles.Length, simulation.InitialCapital, _readinessOptions);
        }

        var initialCapital = simulation.InitialCapital;
        var cash = initialCapital;
        var positionAmount = 0m;
        var averageEntryPrice = 0m;
        var realizedPnl = 0m;

        var buySignals = 0;
        var buyCorrect = 0;
        var sellSignals = 0;
        var sellCorrect = 0;
        var holdSignals = 0;
        var holdCorrect = 0;
        var evaluatedSignals = 0;
        var correctSignals = 0;
        var executedBuys = 0;
        var executedSells = 0;

        var equityCurve = new List<BacktestEquityPointDto>();
        var peakEquity = initialCapital;
        var maxDrawdown = 0m;

        for (var i = query.EmaSlowPeriod + query.MacdSignalPeriod; i < candles.Length; i++)
        {
            var current = candles[i];
            var close = current.Close.Value;

            if (positionAmount > 0 && averageEntryPrice > 0)
            {
                var stopLossPrice = averageEntryPrice * (1 - query.StopLossPercent);
                var takeProfitPrice = averageEntryPrice * (1 + query.TakeProfitPercent);

                if (close <= stopLossPrice || close >= takeProfitPrice)
                {
                    var proceeds = positionAmount * close;
                    var cost = positionAmount * averageEntryPrice;
                    realizedPnl += proceeds - cost;
                    cash += proceeds;
                    positionAmount = 0m;
                    averageEntryPrice = 0m;
                    executedSells++;
                }
            }

            var closes = candles.Take(i + 1).Select(x => x.Close.Value).ToArray();
            var signalType = GenerateSignal(closes, query);

            if (signalType == SignalType.Buy)
            {
                buySignals++;
                var capacity = Math.Max(0m, query.MaxPositionSize - positionAmount);
                var affordable = close <= 0 ? 0m : cash / close;
                var buyAmount = Math.Min(query.DefaultOrderSize, Math.Min(capacity, affordable));

                if (buyAmount > 0)
                {
                    var cost = buyAmount * close;
                    cash -= cost;

                    var totalCostBefore = averageEntryPrice * positionAmount;
                    positionAmount += buyAmount;
                    averageEntryPrice = positionAmount == 0 ? 0m : (totalCostBefore + cost) / positionAmount;
                    executedBuys++;
                }
            }
            else if (signalType == SignalType.Sell)
            {
                sellSignals++;
                if (positionAmount > 0)
                {
                    var proceeds = positionAmount * close;
                    var cost = positionAmount * averageEntryPrice;
                    realizedPnl += proceeds - cost;
                    cash += proceeds;
                    positionAmount = 0m;
                    averageEntryPrice = 0m;
                    executedSells++;
                }
            }
            else
            {
                holdSignals++;
            }

            var evaluationIndex = FindFutureIndex(candles, i, query.LookaheadMinutes);
            if (evaluationIndex >= 0)
            {
                var futureClose = candles[evaluationIndex].Close.Value;
                if (close > 0)
                {
                    var move = (futureClose - close) / close;
                    evaluatedSignals++;

                    var isCorrect = signalType switch
                    {
                        SignalType.Buy => move >= query.HoldTolerancePercent,
                        SignalType.Sell => move <= -query.HoldTolerancePercent,
                        SignalType.Hold => Math.Abs(move) < query.HoldTolerancePercent,
                        _ => false
                    };

                    if (isCorrect)
                    {
                        correctSignals++;
                    }

                    switch (signalType)
                    {
                        case SignalType.Buy when isCorrect:
                            buyCorrect++;
                            break;
                        case SignalType.Sell when isCorrect:
                            sellCorrect++;
                            break;
                        case SignalType.Hold when isCorrect:
                            holdCorrect++;
                            break;
                    }
                }
            }

            var equity = cash + (positionAmount * close);
            peakEquity = Math.Max(peakEquity, equity);
            if (peakEquity > 0)
            {
                var drawdown = (peakEquity - equity) / peakEquity;
                maxDrawdown = Math.Max(maxDrawdown, drawdown);
            }

            equityCurve.Add(new BacktestEquityPointDto(current.Timestamp, close, equity));
        }

        var finalClose = candles[^1].Close.Value;
        var finalEquity = cash + (positionAmount * finalClose);
        var unrealizedPnl = positionAmount > 0 && averageEntryPrice > 0
            ? (finalClose - averageEntryPrice) * positionAmount
            : 0m;
        var totalReturn = initialCapital == 0 ? 0m : (finalEquity - initialCapital) / initialCapital;
        var readiness = BuildReadiness(
            evaluatedSignals,
            Ratio(correctSignals, evaluatedSignals),
            totalReturn,
            maxDrawdown,
            executedBuys + executedSells,
            _readinessOptions);

        return new HistoricalBacktestDto(
            simulation.Id,
            fromUtc,
            toUtc,
            candles.Length,
            evaluatedSignals,
            correctSignals,
            Ratio(correctSignals, evaluatedSignals),
            buySignals,
            buyCorrect,
            Ratio(buyCorrect, buySignals),
            sellSignals,
            sellCorrect,
            Ratio(sellCorrect, sellSignals),
            holdSignals,
            holdCorrect,
            Ratio(holdCorrect, holdSignals),
            initialCapital,
            finalEquity,
            realizedPnl,
            unrealizedPnl,
            totalReturn,
            maxDrawdown,
            executedBuys,
            executedSells,
            positionAmount,
            averageEntryPrice,
            DownsampleCurve(equityCurve, query.MaxCurvePoints),
            readiness);
    }

    private static SignalType GenerateSignal(IReadOnlyList<decimal> closes, GetHistoricalBacktestQuery query)
    {
        var minimumCandles = Math.Max(query.EmaSlowPeriod + query.MacdSignalPeriod, query.RsiPeriod + 1);
        if (closes.Count < minimumCandles)
        {
            return SignalType.Hold;
        }

        var rsi = CalculateRsi(closes, query.RsiPeriod);
        var emaFast = CalculateEma(closes, query.EmaFastPeriod);
        var emaSlow = CalculateEma(closes, query.EmaSlowPeriod);
        var (macd, macdSignal) = CalculateMacd(closes, query.EmaFastPeriod, query.EmaSlowPeriod, query.MacdSignalPeriod);

        var score = 0;

        if (rsi <= query.RsiOversold)
        {
            score += 1;
        }
        else if (rsi >= query.RsiOverbought)
        {
            score -= 1;
        }

        if (emaFast > emaSlow)
        {
            score += 1;
        }
        else if (emaFast < emaSlow)
        {
            score -= 1;
        }

        if (macd > macdSignal)
        {
            score += 1;
        }
        else if (macd < macdSignal)
        {
            score -= 1;
        }

        if (score >= query.BuyScoreThreshold)
        {
            return SignalType.Buy;
        }

        if (score <= query.SellScoreThreshold)
        {
            return SignalType.Sell;
        }

        return SignalType.Hold;
    }

    private static decimal CalculateRsi(IReadOnlyList<decimal> closes, int period)
    {
        if (closes.Count <= period)
        {
            throw new ArgumentException("Not enough data points to calculate RSI.", nameof(closes));
        }

        var gains = 0m;
        var losses = 0m;

        for (var i = 1; i <= period; i++)
        {
            var change = closes[i] - closes[i - 1];
            if (change >= 0)
            {
                gains += change;
            }
            else
            {
                losses -= change;
            }
        }

        var avgGain = gains / period;
        var avgLoss = losses / period;

        for (var i = period + 1; i < closes.Count; i++)
        {
            var change = closes[i] - closes[i - 1];
            var gain = change > 0 ? change : 0m;
            var loss = change < 0 ? -change : 0m;

            avgGain = ((avgGain * (period - 1)) + gain) / period;
            avgLoss = ((avgLoss * (period - 1)) + loss) / period;
        }

        if (avgLoss == 0)
        {
            return 100m;
        }

        var rs = avgGain / avgLoss;
        return 100m - (100m / (1m + rs));
    }

    private static decimal CalculateEma(IReadOnlyList<decimal> values, int period)
    {
        if (values.Count < period)
        {
            throw new ArgumentException("Not enough data points to calculate EMA.", nameof(values));
        }

        return BuildEmaSeries(values, period)[^1];
    }

    private static (decimal Macd, decimal Signal) CalculateMacd(
        IReadOnlyList<decimal> closes,
        int fastPeriod,
        int slowPeriod,
        int signalPeriod)
    {
        if (closes.Count < slowPeriod + signalPeriod)
        {
            throw new ArgumentException("Not enough data points to calculate MACD.", nameof(closes));
        }

        var emaFast = BuildEmaSeries(closes, fastPeriod);
        var emaSlow = BuildEmaSeries(closes, slowPeriod);

        var macdSeries = new List<decimal>();
        for (var i = slowPeriod - 1; i < closes.Count; i++)
        {
            macdSeries.Add(emaFast[i] - emaSlow[i]);
        }

        var signalSeries = BuildEmaSeries(macdSeries, signalPeriod);
        return (macdSeries[^1], signalSeries[^1]);
    }

    private static decimal[] BuildEmaSeries(IReadOnlyList<decimal> values, int period)
    {
        if (values.Count < period)
        {
            throw new ArgumentException("Not enough data points to calculate EMA series.", nameof(values));
        }

        var ema = new decimal[values.Count];
        var smoothing = 2m / (period + 1);

        var initial = values.Take(period).Average();
        for (var i = 0; i < period - 1; i++)
        {
            ema[i] = initial;
        }

        ema[period - 1] = initial;

        for (var i = period; i < values.Count; i++)
        {
            ema[i] = (values[i] * smoothing) + (ema[i - 1] * (1 - smoothing));
        }

        return ema;
    }

    private static int FindFutureIndex(IReadOnlyList<MarketData> candles, int currentIndex, int lookaheadMinutes)
    {
        var target = candles[currentIndex].Timestamp.AddMinutes(lookaheadMinutes);
        for (var i = currentIndex + 1; i < candles.Count; i++)
        {
            if (candles[i].Timestamp >= target)
            {
                return i;
            }
        }

        return -1;
    }

    private static IReadOnlyCollection<BacktestEquityPointDto> DownsampleCurve(
        IReadOnlyList<BacktestEquityPointDto> curve,
        int maxPoints)
    {
        if (curve.Count <= maxPoints)
        {
            return curve.ToArray();
        }

        var result = new List<BacktestEquityPointDto>(maxPoints);
        var step = (double)(curve.Count - 1) / (maxPoints - 1);

        for (var i = 0; i < maxPoints; i++)
        {
            var index = (int)Math.Round(i * step);
            index = Math.Min(index, curve.Count - 1);
            result.Add(curve[index]);
        }

        return result;
    }

    private static decimal Ratio(int numerator, int denominator)
    {
        return denominator == 0 ? 0m : (decimal)numerator / denominator;
    }

    private static HistoricalBacktestDto Empty(
        Guid simulationId,
        DateTime? fromUtc,
        DateTime? toUtc,
        int totalCandles = 0,
        decimal initialCapital = 0m,
        BacktestReadinessOptions? options = null)
    {
        var from = DateTime.SpecifyKind(fromUtc ?? DateTime.UtcNow.AddDays(-30), DateTimeKind.Utc);
        var to = DateTime.SpecifyKind(toUtc ?? DateTime.UtcNow, DateTimeKind.Utc);

        return new HistoricalBacktestDto(
            simulationId,
            from,
            to,
            totalCandles,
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
            initialCapital,
            initialCapital,
            0m,
            0m,
            0m,
            0m,
            0,
            0,
            0m,
            0m,
            [],
                BuildReadiness(0, 0m, 0m, 0m, 0, options ?? new BacktestReadinessOptions()));
    }

    private static BacktestReadinessDto BuildReadiness(
        int evaluatedSignals,
        decimal accuracy,
        decimal totalReturn,
        decimal maxDrawdown,
        int executedTrades,
        BacktestReadinessOptions options)
    {
        var strengths = new List<string>();
        var risks = new List<string>();
        var score = 0;

        if (evaluatedSignals >= options.MinSignalsStrong)
        {
            score += 20;
            strengths.Add("Sufficient sample size for signal evaluation.");
        }
        else if (evaluatedSignals >= options.MinSignalsModerate)
        {
            score += 12;
            risks.Add("Signal sample size is moderate; results may drift out-of-sample.");
        }
        else
        {
            score += 5;
            risks.Add("Too few evaluated signals for production confidence.");
        }

        if (accuracy >= options.AccuracyStrong)
        {
            score += 30;
            strengths.Add("High directional accuracy.");
        }
        else if (accuracy >= options.AccuracyGood)
        {
            score += 24;
            strengths.Add("Accuracy is above minimum production threshold.");
        }
        else if (accuracy >= options.AccuracyBaseline)
        {
            score += 16;
            risks.Add("Accuracy is only marginally above random baseline.");
        }
        else if (accuracy >= options.AccuracyWeak)
        {
            score += 8;
            risks.Add("Accuracy is below acceptable target.");
        }
        else
        {
            risks.Add("Accuracy is materially weak.");
        }

        if (totalReturn >= options.ReturnStrong)
        {
            score += 20;
            strengths.Add("Backtest return is strong.");
        }
        else if (totalReturn >= options.ReturnGood)
        {
            score += 14;
            strengths.Add("Backtest return is positive.");
        }
        else if (totalReturn >= options.ReturnNonNegative)
        {
            score += 8;
            risks.Add("Return is flat; edge may be too small after fees/slippage.");
        }
        else if (totalReturn >= options.ReturnWeakNegative)
        {
            score += 3;
            risks.Add("Backtest return is negative.");
        }
        else
        {
            risks.Add("Backtest return is strongly negative.");
        }

        if (maxDrawdown <= options.DrawdownExcellent)
        {
            score += 20;
            strengths.Add("Drawdown is controlled.");
        }
        else if (maxDrawdown <= options.DrawdownAcceptable)
        {
            score += 14;
            strengths.Add("Drawdown is acceptable for pilot capital.");
        }
        else if (maxDrawdown <= options.DrawdownElevated)
        {
            score += 8;
            risks.Add("Drawdown is elevated; tighten risk controls.");
        }
        else
        {
            score += 2;
            risks.Add("Drawdown is too high for production.");
        }

        if (executedTrades >= options.MinTradesStrong)
        {
            score += 10;
            strengths.Add("Trade count is sufficient for behavior analysis.");
        }
        else if (executedTrades >= options.MinTradesModerate)
        {
            score += 6;
            risks.Add("Trade count is modest; confidence interval is wide.");
        }
        else
        {
            score += 2;
            risks.Add("Very low trade count; strategy may be over-conservative.");
        }

        score = Math.Max(0, Math.Min(100, score));

        var level = score >= options.ScoreReadyCandidate
            ? "ReadyCandidate"
            : score >= options.ScoreShadowOnly
                ? "ShadowOnly"
                : "NotReady";

        var recommendation = level switch
        {
            "ReadyCandidate" => "Run in shadow mode with strict risk caps, then graduate to small real capital if stability holds.",
            "ShadowOnly" => "Keep in paper trading and iterate on thresholds/risk management before using real capital.",
            _ => "Do not use real capital yet. Improve signal quality and reduce drawdown first."
        };

        return new BacktestReadinessDto(level, score, strengths, risks, recommendation);
    }

    private static void Validate(GetHistoricalBacktestQuery query)
    {
        if (query.LookaheadMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.LookaheadMinutes), "LookaheadMinutes must be greater than zero.");
        }

        if (query.HoldTolerancePercent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.HoldTolerancePercent), "HoldTolerancePercent must be zero or greater.");
        }

        if (query.RsiPeriod < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(query.RsiPeriod), "RsiPeriod must be at least 2.");
        }

        if (query.EmaFastPeriod < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(query.EmaFastPeriod), "EmaFastPeriod must be at least 2.");
        }

        if (query.EmaSlowPeriod <= query.EmaFastPeriod)
        {
            throw new ArgumentOutOfRangeException(nameof(query.EmaSlowPeriod), "EmaSlowPeriod must be greater than EmaFastPeriod.");
        }

        if (query.MacdSignalPeriod < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(query.MacdSignalPeriod), "MacdSignalPeriod must be at least 2.");
        }

        if (query.DefaultOrderSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.DefaultOrderSize), "DefaultOrderSize must be greater than zero.");
        }

        if (query.MaxPositionSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.MaxPositionSize), "MaxPositionSize must be greater than zero.");
        }

        if (query.StopLossPercent < 0 || query.StopLossPercent >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(query.StopLossPercent), "StopLossPercent must be between 0 and 1.");
        }

        if (query.TakeProfitPercent <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.TakeProfitPercent), "TakeProfitPercent must be greater than zero.");
        }

        if (query.MaxCurvePoints < 10)
        {
            throw new ArgumentOutOfRangeException(nameof(query.MaxCurvePoints), "MaxCurvePoints must be at least 10.");
        }
    }
}