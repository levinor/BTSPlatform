namespace BTSPlatform.Application.Configuration;

public sealed class BacktestReadinessOptions
{
    public const string SectionName = "BacktestReadiness";

    public int MinSignalsStrong { get; init; } = 120;
    public int MinSignalsModerate { get; init; } = 60;

    public decimal AccuracyStrong { get; init; } = 0.60m;
    public decimal AccuracyGood { get; init; } = 0.55m;
    public decimal AccuracyBaseline { get; init; } = 0.50m;
    public decimal AccuracyWeak { get; init; } = 0.45m;

    public decimal ReturnStrong { get; init; } = 0.10m;
    public decimal ReturnGood { get; init; } = 0.03m;
    public decimal ReturnNonNegative { get; init; } = 0m;
    public decimal ReturnWeakNegative { get; init; } = -0.05m;

    public decimal DrawdownExcellent { get; init; } = 0.06m;
    public decimal DrawdownAcceptable { get; init; } = 0.10m;
    public decimal DrawdownElevated { get; init; } = 0.15m;

    public int MinTradesStrong { get; init; } = 20;
    public int MinTradesModerate { get; init; } = 8;

    public int ScoreReadyCandidate { get; init; } = 75;
    public int ScoreShadowOnly { get; init; } = 55;
}
