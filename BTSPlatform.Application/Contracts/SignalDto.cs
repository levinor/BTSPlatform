namespace BTSPlatform.Application.Contracts;

public sealed record SignalDto(
    Guid Id,
    Guid TradingSimulationId,
    SignalTypeDto SignalType,
    string Reason,
    DateTime Timestamp);

public enum SignalTypeDto
{
    Buy = 0,
    Sell = 1,
    Hold = 2
}