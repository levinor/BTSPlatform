using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;

/// <summary>
/// Backtest parameters. Defaults mirror the live configuration defaults
/// (TradingDecision and Risk sections); the API fills them from the active configuration.
/// Percentages are fractions (0.05 = 5 %). The timeframe is the simulation's.
/// </summary>
public sealed record GetHistoricalBacktestQuery(
    Guid TradingSimulationId,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int LookaheadMinutes = 240,
    decimal HoldTolerancePercent = 0.005m,
    int RsiPeriod = 14,
    int EmaFastPeriod = 12,
    int EmaSlowPeriod = 26,
    int MacdSignalPeriod = 9,
    decimal RsiOversold = 30m,
    decimal RsiOverbought = 70m,
    int BuyScoreThreshold = 1,
    int SellScoreThreshold = -1,
    decimal OrderSizeFraction = 0.25m,
    decimal MaxExposureFraction = 1.0m,
    decimal StopLossPercent = 0.02m,
    decimal TakeProfitPercent = 0.04m,
    decimal MinOrderNotional = 10m,
    int HistoryCandles = 200,
    int MaxCurvePoints = 250) : IQuery<HistoricalBacktestDto>;
