using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;
using BTSPlatform.Application.UseCases.Queries.GetSignalPerformance;
using BTSPlatform.Application.UseCases.Queries.CalculatePortfolioStats;
using BTSPlatform.Application.UseCases.Queries.GetMarketData;
using BTSPlatform.Application.UseCases.Queries.GetOpenPositions;
using BTSPlatform.Application.UseCases.Queries.GetSignals;
using BTSPlatform.Application.UseCases.Queries.GetTradeHistory;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace BTSPlatform.API.Endpoints;

public static class TradingDataEndpoints
{
    public static IEndpointRouteBuilder MapTradingDataEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/simulations/{id:guid}")
            .WithTags("Trading Data");

        group.MapGet("/trades", GetTrades)
            .WithName("GetTrades")
            .WithDescription("Get trade history for a simulation");

        group.MapGet("/positions", GetOpenPositions)
            .WithName("GetOpenPositions")
            .WithDescription("Get open positions for a simulation");

        group.MapGet("/portfolio", GetPortfolioStats)
            .WithName("GetPortfolioStats")
            .WithDescription("Get portfolio statistics for a simulation");

        group.MapGet("/signals", GetSignals)
            .WithName("GetSignals")
            .WithDescription("Get trading signals for a simulation");

        group.MapGet("/signal-performance", GetSignalPerformance)
            .WithName("GetSignalPerformance")
            .WithDescription("Evaluate how accurate the signals were for a simulation");

        group.MapGet("/backtest-historical", GetHistoricalBacktest)
            .WithName("GetHistoricalBacktest")
            .WithDescription("Run a historical walk-forward backtest over CoinGecko OHLC data");

        group.MapGet("/market", GetMarketData)
            .WithName("GetMarketData")
            .WithDescription("Get market data for a simulation");

        return app;
    }

    private static async Task<IResult> GetTrades(
        Guid id,
        IQueryDispatcher queryDispatcher,
        int? limit,
        CancellationToken cancellationToken)
    {
        var query = new GetTradeHistoryQuery(id, limit ?? 200);
        var trades = await queryDispatcher.DispatchAsync<GetTradeHistoryQuery, IReadOnlyCollection<TradeDto>>(query, cancellationToken);
        return Results.Ok(trades);
    }

    private static async Task<IResult> GetOpenPositions(
        Guid id,
        IQueryDispatcher queryDispatcher,
        CancellationToken cancellationToken)
    {
        var query = new GetOpenPositionsQuery(id);
        var positions = await queryDispatcher.DispatchAsync<GetOpenPositionsQuery, IReadOnlyCollection<PositionDto>>(query, cancellationToken);
        return Results.Ok(positions);
    }

    private static async Task<IResult> GetPortfolioStats(
        Guid id,
        IQueryDispatcher queryDispatcher,
        decimal? currentMarketPrice,
        CancellationToken cancellationToken)
    {
        var query = new CalculatePortfolioStatsQuery(id, currentMarketPrice);
        try
        {
            var stats = await queryDispatcher.DispatchAsync<CalculatePortfolioStatsQuery, PortfolioStatsDto>(query, cancellationToken);
            return Results.Ok(stats);
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
    }

    private static async Task<IResult> GetSignals(
        Guid id,
        IQueryDispatcher queryDispatcher,
        int? limit,
        CancellationToken cancellationToken)
    {
        var query = new GetSignalsQuery(id, limit ?? 200);
        var signals = await queryDispatcher.DispatchAsync<GetSignalsQuery, IReadOnlyCollection<SignalDto>>(query, cancellationToken);
        return Results.Ok(signals);
    }

    private static async Task<IResult> GetSignalPerformance(
        Guid id,
        IQueryDispatcher queryDispatcher,
        int? limit,
        int? lookaheadMinutes,
        decimal? holdTolerancePercent,
        CancellationToken cancellationToken)
    {
        var query = new GetSignalPerformanceQuery(
            id,
            limit ?? 200,
            lookaheadMinutes ?? 60,
            holdTolerancePercent ?? 0.005m);

        var performance = await queryDispatcher.DispatchAsync<GetSignalPerformanceQuery, SignalPerformanceDto>(query, cancellationToken);
        return Results.Ok(performance);
    }

    private static async Task<IResult> GetMarketData(
        Guid id,
        IQueryDispatcher queryDispatcher,
        int? limit,
        CancellationToken cancellationToken)
    {
        var query = new GetMarketDataQuery(id, limit ?? 500);
        var marketData = await queryDispatcher.DispatchAsync<GetMarketDataQuery, IReadOnlyCollection<MarketDataDto>>(query, cancellationToken);
        return Results.Ok(marketData);
    }

    private static async Task<IResult> GetHistoricalBacktest(
        Guid id,
        IQueryDispatcher queryDispatcher,
        DateTime? fromUtc,
        DateTime? toUtc,
        int? lookaheadMinutes,
        decimal? holdTolerancePercent,
        int? rsiPeriod,
        int? emaFastPeriod,
        int? emaSlowPeriod,
        int? macdSignalPeriod,
        decimal? rsiOversold,
        decimal? rsiOverbought,
        int? buyScoreThreshold,
        int? sellScoreThreshold,
        decimal? orderSizeFraction,
        decimal? maxExposureFraction,
        decimal? stopLossPercent,
        decimal? takeProfitPercent,
        int? maxCurvePoints,
        IOptions<TradingDecisionOptions> strategyOptions,
        IOptions<RiskOptions> riskOptions,
        CancellationToken cancellationToken)
    {
        // Unless overridden, the backtest uses exactly the live configuration.
        var strategy = strategyOptions.Value;
        var risk = riskOptions.Value;

        var query = new GetHistoricalBacktestQuery(
            id,
            fromUtc,
            toUtc,
            lookaheadMinutes ?? 240,
            holdTolerancePercent ?? 0.005m,
            rsiPeriod ?? strategy.RsiPeriod,
            emaFastPeriod ?? strategy.EmaFastPeriod,
            emaSlowPeriod ?? strategy.EmaSlowPeriod,
            macdSignalPeriod ?? strategy.MacdSignalPeriod,
            rsiOversold ?? strategy.RsiOversold,
            rsiOverbought ?? strategy.RsiOverbought,
            buyScoreThreshold ?? strategy.BuyScoreThreshold,
            sellScoreThreshold ?? strategy.SellScoreThreshold,
            orderSizeFraction ?? risk.OrderSizeFraction,
            maxExposureFraction ?? risk.MaxExposureFraction,
            stopLossPercent ?? risk.StopLossPercent,
            takeProfitPercent ?? risk.TakeProfitPercent,
            risk.MinOrderNotional,
            risk.BuyCooldownMinutes,
            maxCurvePoints ?? 250);

        var report = await queryDispatcher.DispatchAsync<GetHistoricalBacktestQuery, HistoricalBacktestDto>(query, cancellationToken);
        return Results.Ok(report);
    }
}