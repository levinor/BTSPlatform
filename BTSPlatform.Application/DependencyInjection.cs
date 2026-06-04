using BTSPlatform.Application.Services;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Application.UseCases.Commands.CloseTrade;
using BTSPlatform.Application.UseCases.Commands.OpenTrade;
using BTSPlatform.Application.UseCases.Queries.CalculatePortfolioStats;
using BTSPlatform.Application.UseCases.Queries.GetMarketData;
using BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;
using BTSPlatform.Application.UseCases.Queries.GetOpenPositions;
using BTSPlatform.Application.UseCases.Queries.GetSignalPerformance;
using BTSPlatform.Application.UseCases.Queries.GetSignals;
using BTSPlatform.Application.UseCases.Queries.GetTradeHistory;
using Microsoft.Extensions.DependencyInjection;

namespace BTSPlatform.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ITradingSimulationService, TradingSimulationService>();
        services.AddScoped<IQueryDispatcher, QueryDispatcher>();

        services.AddScoped<ICommandHandler<OpenTradeCommand, TradeDto>, OpenTradeCommandHandler>();
        services.AddScoped<ICommandHandler<CloseTradeCommand, TradeDto>, CloseTradeCommandHandler>();

        services.AddScoped<IQueryHandler<GetOpenPositionsQuery, IReadOnlyCollection<PositionDto>>, GetOpenPositionsQueryHandler>();
        services.AddScoped<IQueryHandler<GetTradeHistoryQuery, IReadOnlyCollection<TradeDto>>, GetTradeHistoryQueryHandler>();
        services.AddScoped<IQueryHandler<CalculatePortfolioStatsQuery, PortfolioStatsDto>, CalculatePortfolioStatsQueryHandler>();
        services.AddScoped<IQueryHandler<GetSignalPerformanceQuery, SignalPerformanceDto>, GetSignalPerformanceQueryHandler>();
        services.AddScoped<IQueryHandler<GetHistoricalBacktestQuery, HistoricalBacktestDto>, GetHistoricalBacktestQueryHandler>();
        services.AddScoped<IQueryHandler<GetSignalsQuery, IReadOnlyCollection<SignalDto>>, GetSignalsQueryHandler>();
        services.AddScoped<IQueryHandler<GetMarketDataQuery, IReadOnlyCollection<MarketDataDto>>, GetMarketDataQueryHandler>();

        return services;
    }
}
