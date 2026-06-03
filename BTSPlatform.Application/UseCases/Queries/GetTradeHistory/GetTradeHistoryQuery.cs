using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetTradeHistory;

public sealed record GetTradeHistoryQuery(
    Guid TradingSimulationId,
    int Limit = 200) : IQuery<IReadOnlyCollection<TradeDto>>;