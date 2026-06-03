using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Enums;

namespace BTSPlatform.Application.UseCases.Queries.CalculatePortfolioStats;

public sealed class CalculatePortfolioStatsQueryHandler : IQueryHandler<CalculatePortfolioStatsQuery, PortfolioStatsDto>
{
    private readonly IPositionRepository _positionRepository;

    public CalculatePortfolioStatsQueryHandler(IPositionRepository positionRepository)
    {
        _positionRepository = positionRepository;
    }

    public async Task<PortfolioStatsDto> HandleAsync(CalculatePortfolioStatsQuery query, CancellationToken cancellationToken)
    {
        if (query.CurrentMarketPrice is decimal currentPrice && currentPrice <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.CurrentMarketPrice), "CurrentMarketPrice must be greater than zero.");
        }

        var positions = await _positionRepository.ListBySimulationAsync(query.TradingSimulationId, cancellationToken);
        var closed = positions.Where(x => x.Status == PositionStatus.Closed).ToArray();
        var open = positions.Where(x => x.Status == PositionStatus.Open).ToArray();

        var realizedPnl = closed.Sum(x => x.ProfitLoss);
        var unrealizedPnl = query.CurrentMarketPrice is null
            ? 0m
            : open.Sum(x => (query.CurrentMarketPrice.Value - x.OpenPrice.Value) * x.Amount.Value);

        var totalPnl = realizedPnl + unrealizedPnl;
        var totalInvested = positions.Sum(x => x.OpenPrice.Value * x.Amount.Value);
        var roi = totalInvested == 0 ? 0m : totalPnl / totalInvested;

        var winningClosed = closed.Count(x => x.ProfitLoss > 0);
        var winRate = closed.Length == 0 ? 0m : (decimal)winningClosed / closed.Length;

        return new PortfolioStatsDto(
            query.TradingSimulationId,
            realizedPnl,
            unrealizedPnl,
            totalPnl,
            roi,
            positions.Count,
            open.Length,
            closed.Length,
            winRate);
    }
}