using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.GetOpenPositions;

public sealed class GetOpenPositionsQueryHandler : IQueryHandler<GetOpenPositionsQuery, IReadOnlyCollection<PositionDto>>
{
    private readonly IPositionRepository _positionRepository;

    public GetOpenPositionsQueryHandler(IPositionRepository positionRepository)
    {
        _positionRepository = positionRepository;
    }

    public async Task<IReadOnlyCollection<PositionDto>> HandleAsync(GetOpenPositionsQuery query, CancellationToken cancellationToken)
    {
        var positions = await _positionRepository.ListOpenBySimulationAsync(query.TradingSimulationId, cancellationToken);

        return positions.Select(x => new PositionDto(
            x.Id,
            x.TradingSimulationId,
            x.OpenPrice.Value,
            x.ClosePrice?.Value,
            x.Amount.Value,
            x.ProfitLoss,
            PositionStatusDto.Open)).ToArray();
    }
}