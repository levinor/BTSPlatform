namespace BTSPlatform.Application.Contracts;

public sealed record PositionDto(
    Guid Id,
    Guid TradingSimulationId,
    decimal OpenPrice,
    decimal? ClosePrice,
    decimal Amount,
    decimal ProfitLoss,
    PositionStatusDto Status);