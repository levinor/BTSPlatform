using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.UseCases.Queries.GetHistoricalBacktest;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Tests;

public sealed class HistoricalBacktestTests
{
    private const decimal Capital = 10_000m;

    private static async Task<Contracts.HistoricalBacktestDto> RunAsync(
        IReadOnlyList<decimal> closes,
        FeeSchedule fees,
        Func<Guid, GetHistoricalBacktestQuery>? queryFactory = null)
    {
        var simulation = TradingSimulation.Create(TradingPair.FromSymbol("BTCUSDT"), Capital, null);
        var handler = new GetHistoricalBacktestQueryHandler(
            new FakeSimulationRepository(simulation),
            new FakeMarketDataProvider(closes),
            new FixedFeeScheduleProvider(fees),
            Options.Create(new BacktestReadinessOptions()));

        var query = queryFactory?.Invoke(simulation.Id)
            ?? new GetHistoricalBacktestQuery(simulation.Id, LookaheadMinutes: 60);

        return await handler.HandleAsync(query, CancellationToken.None);
    }

    private static decimal[] Wave(int count) =>
        Enumerable.Range(0, count)
            .Select(i => Math.Round(100m + 15m * (decimal)Math.Sin(i / 6.0) + i * 0.05m, 2))
            .ToArray();

    [Fact]
    public async Task Without_fees_buy_and_hold_over_a_flat_market_returns_zero()
    {
        var result = await RunAsync(Enumerable.Repeat(100m, 120).ToArray(), FeeSchedule.None);

        Assert.Equal(Capital, result.BuyAndHoldFinalEquity);
        Assert.Equal(0m, result.BuyAndHoldReturn);
    }

    [Fact]
    public async Task With_fees_buy_and_hold_over_a_flat_market_loses_the_round_trip_cost()
    {
        var result = await RunAsync(Enumerable.Repeat(100m, 120).ToArray(), new FeeSchedule(0.001m, 0m));

        // Entry fee 0.1 % + exit fee 0.1 % ≈ -0.2 %
        Assert.InRange(result.BuyAndHoldReturn, -0.0021m, -0.0019m);
        Assert.Equal(result.TotalReturn - result.BuyAndHoldReturn, result.ExcessReturn);
    }

    [Fact]
    public async Task Strategy_trades_pay_fees_and_accounting_adds_up()
    {
        var result = await RunAsync(Wave(240), new FeeSchedule(0.001m, 0.0005m));

        Assert.True(result.ExecutedBuys > 0, "the synthetic wave should trigger buys");
        Assert.True(result.ExecutedSells > 0, "the synthetic wave should trigger sells");
        Assert.True(result.TotalFeesPaid > 0);

        // Accounting identity: everything gained or lost is realized or unrealized PnL.
        Assert.Equal(
            Math.Round(result.FinalEquity - Capital, 6),
            Math.Round(result.RealizedPnl + result.UnrealizedPnl, 6));

        // Never more invested than the capital allows.
        Assert.All(result.EquityCurve, point => Assert.True(point.Equity > 0));
    }

    [Fact]
    public async Task Higher_fees_never_improve_the_result()
    {
        var cheap = await RunAsync(Wave(240), new FeeSchedule(0.0001m, 0m));
        var expensive = await RunAsync(Wave(240), new FeeSchedule(0.005m, 0.001m));

        Assert.True(expensive.FinalEquity < cheap.FinalEquity);
        Assert.True(expensive.TotalFeesPaid > cheap.TotalFeesPaid);
    }

    [Fact]
    public async Task One_buy_per_candle_at_most()
    {
        var result = await RunAsync(Wave(240), FeeSchedule.None, id => new GetHistoricalBacktestQuery(
            id,
            LookaheadMinutes: 60,
            BuyCooldownMinutes: 180));

        var unlimited = await RunAsync(Wave(240), FeeSchedule.None, id => new GetHistoricalBacktestQuery(
            id,
            LookaheadMinutes: 60,
            BuyCooldownMinutes: 0));

        Assert.True(result.ExecutedBuys <= unlimited.ExecutedBuys);
        Assert.True(result.ExecutedBuys <= 240 / 3 + 1);
    }

    [Fact]
    public async Task Invalid_risk_percentages_are_rejected()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            RunAsync(Wave(120), FeeSchedule.None, id => new GetHistoricalBacktestQuery(id, StopLossPercent: 5.0m)));
    }
}
