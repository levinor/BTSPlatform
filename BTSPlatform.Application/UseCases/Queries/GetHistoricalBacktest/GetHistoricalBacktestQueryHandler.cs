using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Indicators;
using BTSPlatform.Domain.Services;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;

/// <summary>
/// Replays the indicator strategy over historical candles. Accounting goes through an in-memory
/// <see cref="TradingSimulation"/> (never persisted), so cash, fees and position rules are exactly
/// the ones used by live simulation. The result is compared against buying and holding.
/// </summary>
public sealed class GetHistoricalBacktestQueryHandler : IQueryHandler<GetHistoricalBacktestQuery, HistoricalBacktestDto>
{
    private readonly ITradingSimulationRepository _simulationRepository;
    private readonly IMarketDataProvider _marketDataProvider;
    private readonly IFeeScheduleProvider _feeScheduleProvider;
    private readonly BacktestReadinessOptions _readinessOptions;

    public GetHistoricalBacktestQueryHandler(
        ITradingSimulationRepository simulationRepository,
        IMarketDataProvider marketDataProvider,
        IFeeScheduleProvider feeScheduleProvider,
        IOptions<BacktestReadinessOptions> readinessOptions)
    {
        _simulationRepository = simulationRepository;
        _marketDataProvider = marketDataProvider;
        _feeScheduleProvider = feeScheduleProvider;
        _readinessOptions = readinessOptions.Value;
    }

    public async Task<HistoricalBacktestDto> HandleAsync(GetHistoricalBacktestQuery query, CancellationToken cancellationToken)
    {
        var riskLimits = Validate(query);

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

        var fees = await _feeScheduleProvider.GetForAsync(simulation, cancellationToken);
        var firstIndex = query.EmaSlowPeriod + query.MacdSignalPeriod;

        var account = StartAccount(simulation);
        var benchmark = StartAccount(simulation);

        // Buy & hold: all capital on the first evaluated candle. With a capital too small to buy
        // the minimum quantity it simply stays in cash (return 0).
        benchmark.Buy(
            new Price(candles[firstIndex].Close.Value),
            benchmark.CashBalance,
            fees,
            candles[firstIndex].Timestamp);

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
        var initialCapital = simulation.InitialCapital;
        var peakEquity = initialCapital;
        var maxDrawdown = 0m;

        for (var i = firstIndex; i < candles.Length; i++)
        {
            var current = candles[i];
            var close = current.Close.Value;
            var price = new Price(close);

            // Like the live engine: a stop-loss / take-profit is that candle's signal (SELL),
            // so the strategy cannot buy back on the same candle.
            var closes = candles.Take(i + 1).Select(x => x.Close.Value).ToArray();
            var signalType = RiskPolicy.EvaluateProtectiveExit(account, price, riskLimits) != ProtectiveExit.None
                ? SignalType.Sell
                : GenerateSignal(closes, query);

            if (signalType == SignalType.Buy)
            {
                buySignals++;
                if (account.CanBuyAt(current.Timestamp, riskLimits.BuyCooldown))
                {
                    var budget = RiskPolicy.CalculateBuyBudget(account, price, riskLimits);
                    if (budget > 0 && account.Buy(price, budget, fees, current.Timestamp, riskLimits.MinOrderNotional) is not null)
                    {
                        executedBuys++;
                    }
                }
            }
            else if (signalType == SignalType.Sell)
            {
                sellSignals++;
                if (account.CloseAllPositions(price, fees, current.Timestamp) is not null)
                {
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
                    switch (signalType)
                    {
                        case SignalType.Buy:
                            buyCorrect++;
                            break;
                        case SignalType.Sell:
                            sellCorrect++;
                            break;
                        case SignalType.Hold:
                            holdCorrect++;
                            break;
                    }
                }
            }

            var equity = account.Equity(price);
            peakEquity = Math.Max(peakEquity, equity);
            if (peakEquity > 0)
            {
                maxDrawdown = Math.Max(maxDrawdown, (peakEquity - equity) / peakEquity);
            }

            equityCurve.Add(new BacktestEquityPointDto(current.Timestamp, close, equity));
        }

        var finalPrice = new Price(candles[^1].Close.Value);
        var finalEquity = account.LiquidationValue(finalPrice, fees);
        var realizedPnl = account.Positions
            .Where(x => x.Status == PositionStatus.Closed)
            .Sum(x => x.ProfitLoss);
        var openCostBasis = account.OpenPositions.Sum(x => x.CostBasis);
        var unrealizedPnl = finalEquity - account.CashBalance - openCostBasis;
        var totalReturn = (finalEquity - initialCapital) / initialCapital;

        var buyAndHoldFinalEquity = benchmark.LiquidationValue(finalPrice, fees);
        var buyAndHoldReturn = (buyAndHoldFinalEquity - initialCapital) / initialCapital;
        var excessReturn = totalReturn - buyAndHoldReturn;

        var accuracy = Ratio(correctSignals, evaluatedSignals);
        var readiness = BuildReadiness(
            evaluatedSignals,
            accuracy,
            totalReturn,
            maxDrawdown,
            executedBuys + executedSells,
            excessReturn,
            _readinessOptions);

        return new HistoricalBacktestDto(
            simulation.Id,
            fromUtc,
            toUtc,
            candles.Length,
            evaluatedSignals,
            correctSignals,
            accuracy,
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
            account.OpenQuantity,
            account.AverageEntryPrice,
            DownsampleCurve(equityCurve, query.MaxCurvePoints),
            readiness,
            account.FeesPaid,
            buyAndHoldFinalEquity,
            buyAndHoldReturn,
            excessReturn);
    }

    private static TradingSimulation StartAccount(TradingSimulation source)
    {
        var account = TradingSimulation.Create(source.Pair, source.InitialCapital, source.PreferredExchange);
        account.MarkRunning();
        return account;
    }

    private static SignalType GenerateSignal(IReadOnlyList<decimal> closes, GetHistoricalBacktestQuery query)
    {
        var minimumCandles = Math.Max(query.EmaSlowPeriod + query.MacdSignalPeriod, query.RsiPeriod + 1);
        if (closes.Count < minimumCandles)
        {
            return SignalType.Hold;
        }

        var rsi = TechnicalIndicators.CalculateRsi(closes, query.RsiPeriod);
        var emaFast = TechnicalIndicators.CalculateEma(closes, query.EmaFastPeriod);
        var emaSlow = TechnicalIndicators.CalculateEma(closes, query.EmaSlowPeriod);
        var (macd, macdSignal, _) = TechnicalIndicators.CalculateMacd(
            closes, query.EmaFastPeriod, query.EmaSlowPeriod, query.MacdSignalPeriod);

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
            BuildReadiness(0, 0m, 0m, 0m, 0, 0m, options ?? new BacktestReadinessOptions()),
            0m,
            initialCapital,
            0m,
            0m);
    }

    private static BacktestReadinessDto BuildReadiness(
        int evaluatedSignals,
        decimal accuracy,
        decimal totalReturn,
        decimal maxDrawdown,
        int executedTrades,
        decimal excessReturn,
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
            risks.Add("Return is flat after fees and slippage.");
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

        if (excessReturn < 0)
        {
            risks.Add("Strategy underperforms simply buying and holding over the same period.");
        }
        else if (excessReturn > 0)
        {
            strengths.Add("Strategy beats buying and holding over the same period.");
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

    private static RiskLimits Validate(GetHistoricalBacktestQuery query)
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

        if (query.MaxCurvePoints < 10)
        {
            throw new ArgumentOutOfRangeException(nameof(query.MaxCurvePoints), "MaxCurvePoints must be at least 10.");
        }

        // Risk parameters are validated by the domain rules.
        return new RiskLimits(
            query.OrderSizeFraction,
            query.MaxExposureFraction,
            query.StopLossPercent,
            query.TakeProfitPercent,
            query.MinOrderNotional,
            TimeSpan.FromMinutes(query.BuyCooldownMinutes));
    }
}
