using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Commands.CloseTrade;

public sealed record CloseTradeCommand(
    Guid TradingSimulationId,
    Guid TradeId,
    decimal? ExecutionPrice) : ICommand<TradeDto>;