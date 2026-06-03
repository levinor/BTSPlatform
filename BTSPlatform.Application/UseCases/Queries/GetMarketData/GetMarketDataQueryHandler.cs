using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetMarketData;

public sealed class GetMarketDataQueryHandler : IQueryHandler<GetMarketDataQuery, IReadOnlyCollection<MarketDataDto>>
{
    private readonly IMarketDataRepository _marketDataRepository;

    public GetMarketDataQueryHandler(IMarketDataRepository marketDataRepository)
    {
        _marketDataRepository = marketDataRepository;
    }

    public async Task<IReadOnlyCollection<MarketDataDto>> HandleAsync(GetMarketDataQuery query, CancellationToken cancellationToken)
    {
        var marketData = await _marketDataRepository.ListBySimulationAsync(query.TradingSimulationId, query.Limit, cancellationToken);
        return marketData.Select(ToDto).ToArray();
    }

    private static MarketDataDto ToDto(Domain.Entities.MarketData marketData)
    {
        return new MarketDataDto(
            marketData.Id,
            marketData.TradingSimulationId,
            marketData.Open.Value,
            marketData.High.Value,
            marketData.Low.Value,
            marketData.Close.Value,
            marketData.Volume,
            marketData.Timestamp);
    }
}