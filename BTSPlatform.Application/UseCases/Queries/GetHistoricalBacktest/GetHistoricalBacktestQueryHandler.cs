using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Abstractions.Time;
using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Common;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Application.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.Strategies;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;

/// <summary>
/// Replays history through <see cref="TradingCycleEngine"/>, the same cycle the live runner uses:
/// for each closed candle, stops are checked against its low/high and the strategy decides at its close.
/// Accounting goes through an in-memory <see cref="TradingSimulation"/> (never persisted) and the
/// result is compared against buying and holding.
/// </summary>
public sealed class GetHistoricalBacktestQueryHandler : IQueryHandler<GetHistoricalBacktestQuery, HistoricalBacktestDto>
{
    /// <summary>Candles one request may replay, warm-up included: all of BTC/USDT since 2019 at 4h fits.</summary>
    public const int MaxCandlesPerBacktest = 25_000;

    /// <summary>Longest lookahead used to score signals (30 days).</summary>
    public const int MaxLookaheadMinutes = 30 * 24 * 60;

    /// <summary>No exchange data exists before this date (Binance lists BTC/USDT from August 2017).</summary>
    public static readonly DateTime EarliestDateUtc = new(2017, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ITradingSimulationRepository _simulationRepository;
    private readonly ICandleFeed _candleFeed;
    private readonly IClock _clock;
    private readonly IBroker _broker;
    private readonly IFeeScheduleProvider _feeScheduleProvider;
    private readonly BacktestReadinessOptions _readinessOptions;

    public GetHistoricalBacktestQueryHandler(
        ITradingSimulationRepository simulationRepository,
        ICandleFeed candleFeed,
        IClock clock,
        IBroker broker,
        IFeeScheduleProvider feeScheduleProvider,
        IOptions<BacktestReadinessOptions> readinessOptions)
    {
        _simulationRepository = simulationRepository;
        _candleFeed = candleFeed;
        _clock = clock;
        _broker = broker;
        _feeScheduleProvider = feeScheduleProvider;
        _readinessOptions = readinessOptions.Value;
    }

    public async Task<HistoricalBacktestDto> HandleAsync(GetHistoricalBacktestQuery query, CancellationToken cancellationToken)
    {
        var (strategy, riskLimits) = Validate(query);

        var simulation = await _simulationRepository.GetByIdAsync(query.TradingSimulationId, cancellationToken);
        if (simulation is null)
        {
            return Empty(query.TradingSimulationId, query.FromUtc, query.ToUtc, options: _readinessOptions);
        }

        var now = _clock.UtcNow;
        var toUtc = DateTime.SpecifyKind(query.ToUtc ?? now, DateTimeKind.Utc);
        if (toUtc < EarliestDateUtc || (query.FromUtc is DateTime requestedFrom && requestedFrom < EarliestDateUtc))
        {
            throw new InvalidRequestException($"FromUtc and ToUtc must not be earlier than {EarliestDateUtc:yyyy-MM-dd}.");
        }

        var fromUtc = DateTime.SpecifyKind(query.FromUtc ?? toUtc.AddDays(-90), DateTimeKind.Utc);
        if (fromUtc >= toUtc)
        {
            throw new InvalidRequestException("FromUtc must be earlier than ToUtc.");
        }

        // Bounded work per request: the period plus the warm-up, counted in candles of the timeframe.
        var timeframe = simulation.Timeframe;
        var candleBudget = (toUtc - fromUtc).Ticks / timeframe.Duration.Ticks + query.HistoryCandles;
        if (candleBudget > MaxCandlesPerBacktest)
        {
            throw new InvalidRequestException(
                $"The period needs about {candleBudget} {timeframe.Code} candles (warm-up included); the maximum is {MaxCandlesPerBacktest}. Shorten the period.");
        }

        // Load enough candles before the period for the indicators to warm up, so the first
        // evaluated candle already gets a real decision. ToUtc is a hard end: a candle that
        // closes after it is not part of the period.
        var warmupStart = fromUtc - timeframe.Duration * query.HistoryCandles;
        var fetched = await _candleFeed.GetClosedCandlesAsync(
            simulation.Pair, timeframe, warmupStart, toUtc, now, cancellationToken);
        var candles = fetched.Where(x => timeframe.CloseTimeOf(x.OpenTimeUtc) <= toUtc).ToArray();

        var firstIndex = FirstEvaluatedIndex(candles, fromUtc, strategy.MinimumCandles);
        if (firstIndex < 0)
        {
            // No candle was evaluated (warm-up candles alone do not count).
            return Empty(simulation.Id, fromUtc, toUtc, 0, simulation.InitialCapital, _readinessOptions);
        }

        var fees = await _feeScheduleProvider.GetForAsync(simulation, cancellationToken);
        var engine = new TradingCycleEngine(_broker);
        var account = StartAccount(simulation);
        var benchmark = StartAccount(simulation);

        // Buy & hold: all capital at the close of the first evaluated candle (when the strategy
        // takes its first decision). With a capital too small to buy it simply stays in cash.
        benchmark.Buy(
            new Price(candles[firstIndex].Close),
            benchmark.CashBalance,
            fees,
            timeframe.CloseTimeOf(candles[firstIndex].OpenTimeUtc));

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
            var closeTime = timeframe.CloseTimeOf(current.OpenTimeUtc);

            // Same window as live: the latest HistoryCandles closed candles.
            var windowStart = Math.Max(0, i + 1 - query.HistoryCandles);
            var window = new ArraySegment<Candle>(candles, windowStart, i + 1 - windowStart);

            var outcome = await engine.RunAsync(
                account,
                new CycleContext(strategy, riskLimits, window, MarketMove.FromCandle(current), closeTime),
                cancellationToken);

            executedBuys += outcome.Trades.Count(x => x.Type == TradeType.Buy);
            executedSells += outcome.Trades.Count(x => x.Type == TradeType.Sell);

            if (outcome.Decision is SignalType decision)
            {
                switch (decision)
                {
                    case SignalType.Buy:
                        buySignals++;
                        break;
                    case SignalType.Sell:
                        sellSignals++;
                        break;
                    default:
                        holdSignals++;
                        break;
                }

                var evaluationIndex = FindFutureIndex(candles, i, query.LookaheadMinutes);
                if (evaluationIndex >= 0)
                {
                    var move = (candles[evaluationIndex].Close - current.Close) / current.Close;
                    evaluatedSignals++;

                    var isCorrect = decision switch
                    {
                        SignalType.Buy => move >= query.HoldTolerancePercent,
                        SignalType.Sell => move <= -query.HoldTolerancePercent,
                        _ => Math.Abs(move) < query.HoldTolerancePercent
                    };

                    if (isCorrect)
                    {
                        correctSignals++;
                        switch (decision)
                        {
                            case SignalType.Buy:
                                buyCorrect++;
                                break;
                            case SignalType.Sell:
                                sellCorrect++;
                                break;
                            default:
                                holdCorrect++;
                                break;
                        }
                    }
                }
            }

            var equity = account.Equity(new Price(current.Close));
            peakEquity = Math.Max(peakEquity, equity);
            if (peakEquity > 0)
            {
                maxDrawdown = Math.Max(maxDrawdown, (peakEquity - equity) / peakEquity);
            }

            equityCurve.Add(new BacktestEquityPointDto(closeTime, current.Close, equity));
        }

        var finalPrice = new Price(candles[^1].Close);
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
            candles.Length - firstIndex,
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

    /// <summary>
    /// First candle opening at or after <paramref name="fromUtc"/> that has enough history before it
    /// for the strategy; -1 when there is none.
    /// </summary>
    private static int FirstEvaluatedIndex(IReadOnlyList<Candle> candles, DateTime fromUtc, int minimumCandles)
    {
        for (var i = minimumCandles - 1; i < candles.Count; i++)
        {
            if (candles[i].OpenTimeUtc >= fromUtc)
            {
                return i;
            }
        }

        return -1;
    }

    private static TradingSimulation StartAccount(TradingSimulation source)
    {
        var account = TradingSimulation.Create(source.Pair, source.InitialCapital, source.PreferredExchange, source.Timeframe);
        account.MarkRunning();
        return account;
    }

    /// <summary>First candle opening at or after the lookahead target (binary search: candles are ascending); -1 if none.</summary>
    private static int FindFutureIndex(IReadOnlyList<Candle> candles, int currentIndex, int lookaheadMinutes)
    {
        var target = candles[currentIndex].OpenTimeUtc.AddMinutes(lookaheadMinutes);
        int low = currentIndex + 1, high = candles.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (candles[middle].OpenTimeUtc >= target)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low < candles.Count ? low : -1;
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

    private static (IStrategy Strategy, RiskLimits Limits) Validate(GetHistoricalBacktestQuery query)
    {
        if (query.LookaheadMinutes <= 0 || query.LookaheadMinutes > MaxLookaheadMinutes)
        {
            throw new InvalidRequestException($"LookaheadMinutes must be between 1 and {MaxLookaheadMinutes}.");
        }

        if (query.HoldTolerancePercent < 0)
        {
            throw new InvalidRequestException("HoldTolerancePercent must be zero or greater.");
        }

        if (query.MaxCurvePoints < 10)
        {
            throw new InvalidRequestException("MaxCurvePoints must be at least 10.");
        }

        // Strategy and risk parameters are validated by the domain rules.
        var strategy = InvalidRequestException.Validate(() => new IndicatorScoreStrategy(new IndicatorStrategySettings(
            query.RsiPeriod,
            query.EmaFastPeriod,
            query.EmaSlowPeriod,
            query.MacdSignalPeriod,
            query.RsiOversold,
            query.RsiOverbought,
            query.BuyScoreThreshold,
            query.SellScoreThreshold)));

        if (query.HistoryCandles < strategy.MinimumCandles)
        {
            throw new InvalidRequestException($"HistoryCandles must be at least {strategy.MinimumCandles}.");
        }

        var limits = InvalidRequestException.Validate(() => new RiskLimits(
            query.OrderSizeFraction,
            query.MaxExposureFraction,
            query.StopLossPercent,
            query.TakeProfitPercent,
            query.MinOrderNotional));

        return (strategy, limits);
    }
}
