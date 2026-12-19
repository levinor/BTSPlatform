namespace BTSPlatform.Infrastructure.Configuration;

public sealed class SimulationModeOptions
{
    public const string SectionName = "SimulationMode";

    public bool Enabled { get; init; } = true;
    public int CycleIntervalSeconds { get; init; } = 5;
    public decimal DefaultOrderSize { get; init; } = 0.1m;
    public decimal MaxPositionSize { get; init; } = 1.0m;

    // Optional fixed values for deterministic tests.
    public DateTime? FixedTimestampUtc { get; init; }
    public decimal? FixedExecutionPrice { get; init; }
}