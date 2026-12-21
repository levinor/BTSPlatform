namespace BTSPlatform.Application.Contracts;

public sealed record TradeDto(
    Guid Id,
    Guid TradingSimulationId,
    TradeTypeDto Type,
    decimal Amount,
    decimal Price,
    DateTime Timestamp,
    TradeStatusDto Status,
    decimal Fee);