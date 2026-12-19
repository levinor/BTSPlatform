namespace BTSPlatform.Infrastructure.Configuration;

public sealed class TradingDecisionOptions
{
    public const string SectionName = "TradingDecision";

    public int LookbackDays { get; init; } = 30;
    public int RsiPeriod { get; init; } = 14;
    public int EmaFastPeriod { get; init; } = 12;
    public int EmaSlowPeriod { get; init; } = 26;
    public int MacdSignalPeriod { get; init; } = 9;

    public decimal RsiOversold { get; init; } = 30m;
    public decimal RsiOverbought { get; init; } = 70m;

    public int BuyScoreThreshold { get; init; } = 1;
    public int SellScoreThreshold { get; init; } = -1;

    public decimal MaxPositionSize { get; init; } = 1.0m;
    public decimal DefaultOrderSize { get; init; } = 0.1m;
    public decimal StopLossPercent { get; init; } = 0.02m;
    public decimal TakeProfitPercent { get; init; } = 0.04m;
    public string ExecutionProvider { get; init; } = "Paper";
}