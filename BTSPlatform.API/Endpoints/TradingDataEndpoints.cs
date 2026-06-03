using BTSPlatform.Application.Common.CQRS;
using BTSPlatform.Application.Contracts;
using BTSPlatform.Application.UseCases.Queries.CalculatePortfolioStats;
using BTSPlatform.Application.UseCases.Queries.GetMarketData;
using BTSPlatform.Application.UseCases.Queries.GetOpenPositions;
using BTSPlatform.Application.UseCases.Queries.GetSignals;
using BTSPlatform.Application.UseCases.Queries.GetTradeHistory;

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
        var stats = await queryDispatcher.DispatchAsync<CalculatePortfolioStatsQuery, PortfolioStatsDto>(query, cancellationToken);
        return Results.Ok(stats);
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
}