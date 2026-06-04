using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;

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
    int BuyScoreThreshold = 2,
    int SellScoreThreshold = -2,
    decimal DefaultOrderSize = 0.1m,
    decimal MaxPositionSize = 1.0m,
    decimal StopLossPercent = 0.02m,
    decimal TakeProfitPercent = 0.04m,
    int MaxCurvePoints = 250) : IQuery<HistoricalBacktestDto>;