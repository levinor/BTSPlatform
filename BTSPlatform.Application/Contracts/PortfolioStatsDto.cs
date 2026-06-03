namespace BTSPlatform.Application.Contracts;

public sealed record PortfolioStatsDto(
    Guid TradingSimulationId,
    decimal RealizedPnl,
    decimal UnrealizedPnl,
    decimal TotalPnl,
    decimal Roi,
    int TotalPositions,
    int OpenPositions,
    int ClosedPositions,
    decimal WinRate);