namespace BTSPlatform.Infrastructure.Configuration;

public sealed class SimulationModeOptions
{
    public const string SectionName = "SimulationMode";

    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Seconds between runner ticks. Each tick checks stop-loss / take-profit at the current price;
    /// the strategy itself only decides once per closed candle.
    /// </summary>
    public int CycleIntervalSeconds { get; init; } = 60;
}
