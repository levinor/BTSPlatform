namespace BTSPlatform.Application.Contracts;

/// <summary>
/// Backtest result. Final equity values are liquidation values: open positions are valued as if sold
/// at the last close, paying slippage and fees, for both the strategy and buy &amp; hold.
/// <see cref="ExcessReturn"/> = strategy return − buy &amp; hold return.
/// </summary>
public sealed record HistoricalBacktestDto(
    Guid TradingSimulationId,
    DateTime FromUtc,
    DateTime ToUtc,
    int TotalCandles,
    int EvaluatedSignals,
    int CorrectSignals,
    decimal Accuracy,
    int BuySignals,
    int BuyCorrect,
    decimal BuyAccuracy,
    int SellSignals,
    int SellCorrect,
    decimal SellAccuracy,
    int HoldSignals,
    int HoldCorrect,
    decimal HoldAccuracy,
    decimal InitialCapital,
    decimal FinalEquity,
    decimal RealizedPnl,
    decimal UnrealizedPnl,
    decimal TotalReturn,
    decimal MaxDrawdown,
    int ExecutedBuys,
    int ExecutedSells,
    decimal OpenPositionAmount,
    decimal AverageEntryPrice,
    IReadOnlyCollection<BacktestEquityPointDto> EquityCurve,
    BacktestReadinessDto Readiness,
    decimal TotalFeesPaid,
    decimal BuyAndHoldFinalEquity,
    decimal BuyAndHoldReturn,
    decimal ExcessReturn);

public sealed record BacktestEquityPointDto(
    DateTime Timestamp,
    decimal ClosePrice,
    decimal Equity);

public sealed record BacktestReadinessDto(
    string Level,
    int Score,
    IReadOnlyCollection<string> Strengths,
    IReadOnlyCollection<string> Risks,
    string Recommendation);