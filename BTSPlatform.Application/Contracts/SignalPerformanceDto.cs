namespace BTSPlatform.Application.Contracts;

public sealed record SignalPerformanceDto(
    Guid TradingSimulationId,
    int LookaheadMinutes,
    decimal HoldTolerancePercent,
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
    decimal AverageMovePercent);