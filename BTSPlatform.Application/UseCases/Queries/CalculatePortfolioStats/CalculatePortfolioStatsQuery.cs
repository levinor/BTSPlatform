using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;

namespace BTSPlatform.Application.UseCases.Queries.CalculatePortfolioStats;

public sealed record CalculatePortfolioStatsQuery(
    Guid TradingSimulationId,
    decimal? CurrentMarketPrice) : IQuery<PortfolioStatsDto>;