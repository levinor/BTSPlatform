using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Commands.OpenTrade;

public sealed record OpenTradeCommand(
    Guid TradingSimulationId,
    TradeTypeDto Type,
    decimal Amount,
    decimal Price,
    DateTime TimestampUtc) : ICommand<TradeDto>;