using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Enums;

namespace BTSPlatform.Application.UseCases.Queries.GetTradeHistory;

public sealed class GetTradeHistoryQueryHandler : IQueryHandler<GetTradeHistoryQuery, IReadOnlyCollection<TradeDto>>
{
    private readonly ITradeRepository _tradeRepository;

    public GetTradeHistoryQueryHandler(ITradeRepository tradeRepository)
    {
        _tradeRepository = tradeRepository;
    }

    public async Task<IReadOnlyCollection<TradeDto>> HandleAsync(GetTradeHistoryQuery query, CancellationToken cancellationToken)
    {
        var take = query.Limit <= 0 ? 200 : Math.Min(query.Limit, 1000);
        var trades = await _tradeRepository.ListBySimulationAsync(query.TradingSimulationId, take, cancellationToken);

        return trades.Select(x => new TradeDto(
            x.Id,
            x.TradingSimulationId,
            MapTradeType(x.Type),
            x.Amount.Value,
            x.Price.Value,
            x.Timestamp,
            MapTradeStatus(x.Status),
            x.Fee)).ToArray();
    }

    private static TradeTypeDto MapTradeType(TradeType type) => type switch
    {
        TradeType.Buy => TradeTypeDto.Buy,
        TradeType.Sell => TradeTypeDto.Sell,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    private static TradeStatusDto MapTradeStatus(TradeStatus status) => status switch
    {
        TradeStatus.Open => TradeStatusDto.Open,
        TradeStatus.Closed => TradeStatusDto.Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };
}