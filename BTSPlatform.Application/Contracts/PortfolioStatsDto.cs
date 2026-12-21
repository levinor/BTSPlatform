namespace BTSPlatform.Application.Contracts;

/// <summary>
/// Portfolio snapshot. Profit figures are net of fees; <see cref="Roi"/> is measured on the initial capital.
/// <see cref="MarketPrice"/> is 0 when there are no open positions and no price was supplied.
/// </summary>
public sealed record PortfolioStatsDto(
    Guid TradingSimulationId,
    decimal RealizedPnl,
    decimal UnrealizedPnl,
    decimal TotalPnl,
    decimal Roi,
    int TotalPositions,
    int OpenPositions,
    int ClosedPositions,
    decimal WinRate,
    decimal InitialCapital,
    decimal CashBalance,
    decimal Equity,
    decimal FeesPaid,
    decimal MarketPrice);
