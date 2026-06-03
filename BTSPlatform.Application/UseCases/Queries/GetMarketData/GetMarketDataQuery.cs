using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetMarketData;

public sealed record GetMarketDataQuery(
    Guid TradingSimulationId,
    int Limit = 500) : IQuery<IReadOnlyCollection<MarketDataDto>>;