using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Trading;
using BTSPlatform.Domain.Strategies;
using Microsoft.Extensions.Options;
using BTSPlatform.Application.Services;
using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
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

        services.AddScoped<IFeeScheduleProvider, ExchangeFeeScheduleProvider>();
        services.AddScoped<IBroker, SimulatedBroker>();
        services.AddScoped<TradingCycleEngine>();
        services.AddScoped<ILiveTradingCycle, LiveTradingCycle>();

        // Live strategy, built from the validated "TradingDecision" settings.
        services.AddSingleton<IStrategy>(serviceProvider =>
            new IndicatorScoreStrategy(serviceProvider
                .GetRequiredService<IOptions<TradingDecisionOptions>>().Value
                .ToStrategySettings()));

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
