using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Domain.Enums;

namespace BTSPlatform.Application.UseCases.Queries.CalculatePortfolioStats;

public sealed class CalculatePortfolioStatsQueryHandler : IQueryHandler<CalculatePortfolioStatsQuery, PortfolioStatsDto>
{
    private readonly ITradingSimulationRepository _simulationRepository;
    private readonly IPositionRepository _positionRepository;
    private readonly IMarketDataProvider _marketDataProvider;

    public CalculatePortfolioStatsQueryHandler(
        ITradingSimulationRepository simulationRepository,
        IPositionRepository positionRepository,
        IMarketDataProvider marketDataProvider)
    {
        _simulationRepository = simulationRepository;
        _positionRepository = positionRepository;
        _marketDataProvider = marketDataProvider;
    }

    public async Task<PortfolioStatsDto> HandleAsync(CalculatePortfolioStatsQuery query, CancellationToken cancellationToken)
    {
        if (query.CurrentMarketPrice is decimal requestedPrice && requestedPrice <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query.CurrentMarketPrice), "CurrentMarketPrice must be greater than zero.");
        }

        var simulation = await _simulationRepository.GetByIdAsync(query.TradingSimulationId, cancellationToken)
            ?? throw new KeyNotFoundException($"Simulation '{query.TradingSimulationId}' was not found.");

        var positions = await _positionRepository.ListBySimulationAsync(query.TradingSimulationId, cancellationToken);
        var closed = positions.Where(x => x.Status == PositionStatus.Closed).ToArray();
        var open = positions.Where(x => x.Status == PositionStatus.Open).ToArray();

        // The market price only matters with open positions; when flat, stats work even if market data is down.
        var marketPrice = query.CurrentMarketPrice
            ?? (open.Length == 0
                ? 0m
                : await _marketDataProvider.GetLatestPriceAsync(simulation.Pair.ToString(), cancellationToken));

        // Net of fees: closed lots already include both fees; open lots carry their cost basis (entry fee included).
        var realizedPnl = closed.Sum(x => x.ProfitLoss);
        var unrealizedPnl = open.Sum(x => x.Amount.Value * marketPrice - x.CostBasis);
        var equity = simulation.CashBalance + open.Sum(x => x.Amount.Value) * marketPrice;
        var totalPnl = equity - simulation.InitialCapital;
        var roi = totalPnl / simulation.InitialCapital;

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
            winRate,
            simulation.InitialCapital,
            simulation.CashBalance,
            equity,
            simulation.FeesPaid,
            marketPrice);
    }
}
