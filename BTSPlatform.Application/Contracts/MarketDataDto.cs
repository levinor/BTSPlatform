namespace BTSPlatform.Application.Contracts;

public sealed record MarketDataDto(
    Guid Id,
    Guid TradingSimulationId,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close,
    decimal Volume,
    DateTime Timestamp);