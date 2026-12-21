namespace BTSPlatform.Infrastructure.Configuration;

public sealed class MachineLearningOptions
{
    public const string SectionName = "MachineLearning";

    public string Provider { get; init; } = "MarketMomentum";
    public int LookbackHours { get; init; } = 168;
    public int ShortWindow { get; init; } = 12;
    public int LongWindow { get; init; } = 36;
    public int RsiPeriod { get; init; } = 14;
    public decimal BuyThreshold { get; init; } = 0.35m;
    public decimal SellThreshold { get; init; } = 0.35m;
    public decimal PositiveReturnThreshold { get; init; } = 0.003m;
    public decimal NegativeReturnThreshold { get; init; } = -0.003m;
}