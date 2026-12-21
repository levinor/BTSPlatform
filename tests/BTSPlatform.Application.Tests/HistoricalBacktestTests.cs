using BTSPlatform.Application.Common;
using BTSPlatform.Application.Configuration;
using BTSPlatform.Application.Services;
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
        var candles = FakeCandleFeed.FromCloses(closes, simulation.Timeframe);
        var clock = new FakeClock(simulation.Timeframe.CloseTimeOf(candles[^1].OpenTimeUtc));
        var feeProvider = new FixedFeeScheduleProvider(fees);
        var handler = new GetHistoricalBacktestQueryHandler(
            new FakeSimulationRepository(simulation),
            new FakeCandleFeed(candles, simulation.Timeframe, clock),
            clock,
            new SimulatedBroker(feeProvider),
            feeProvider,
            Options.Create(new BacktestReadinessOptions()));

        var query = queryFactory?.Invoke(simulation.Id)
            ?? new GetHistoricalBacktestQuery(simulation.Id, FromUtc: FakeCandleFeed.Start, LookaheadMinutes: 240);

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
    public async Task The_strategy_decides_once_per_evaluated_candle()
    {
        var result = await RunAsync(Wave(240), FeeSchedule.None);

        // One decision per closed candle: never more buys than candles, and every decision is counted.
        Assert.True(result.ExecutedBuys <= result.TotalCandles);
        Assert.Equal(result.TotalCandles, result.BuySignals + result.SellSignals + result.HoldSignals);
    }

    [Fact]
    public async Task A_candle_that_closes_after_ToUtc_is_not_part_of_the_backtest()
    {
        var fourHours = TimeSpan.FromHours(4);
        var candle150Close = FakeCandleFeed.Start + fourHours * 151;

        var atClose = await RunAsync(Wave(240), FeeSchedule.None, id =>
            new GetHistoricalBacktestQuery(id, FromUtc: FakeCandleFeed.Start, ToUtc: candle150Close, LookaheadMinutes: 240));
        var midNextCandle = await RunAsync(Wave(240), FeeSchedule.None, id =>
            new GetHistoricalBacktestQuery(id, FromUtc: FakeCandleFeed.Start, ToUtc: candle150Close.AddHours(2), LookaheadMinutes: 240));

        Assert.Equal(atClose.TotalCandles, midNextCandle.TotalCandles);
        Assert.Equal(atClose.FinalEquity, midNextCandle.FinalEquity);
        Assert.Equal(atClose.ExecutedBuys + atClose.ExecutedSells, midNextCandle.ExecutedBuys + midNextCandle.ExecutedSells);
    }

    [Fact]
    public async Task A_period_with_too_many_candles_is_rejected_before_downloading()
    {
        // 25 000 four-hour candles are about 11.4 years.
        var error = await Assert.ThrowsAsync<InvalidRequestException>(() =>
            RunAsync(Wave(120), FeeSchedule.None, id => new GetHistoricalBacktestQuery(
                id, FromUtc: new DateTime(2017, 1, 1, 0, 0, 0, DateTimeKind.Utc), ToUtc: new DateTime(2029, 1, 1, 0, 0, 0, DateTimeKind.Utc))));

        Assert.Contains("maximum", error.Message);
    }

    [Theory]
    [InlineData(1, 1)]        // year 1: the warm-up would underflow DateTime
    [InlineData(2016, 12)]    // before any exchange data
    public async Task Dates_before_the_exchange_data_are_rejected(int year, int month)
    {
        var early = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            RunAsync(Wave(120), FeeSchedule.None, id => new GetHistoricalBacktestQuery(id, ToUtc: early)));
        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            RunAsync(Wave(120), FeeSchedule.None, id => new GetHistoricalBacktestQuery(id, FromUtc: early)));
    }

    [Fact]
    public async Task Warm_up_candles_alone_do_not_count_as_backtested()
    {
        // Only 20 candles, fewer than the strategy needs: nothing can be evaluated.
        var result = await RunAsync(Enumerable.Repeat(100m, 20).ToArray(), FeeSchedule.None);

        Assert.Equal(0, result.TotalCandles);
    }

    [Fact]
    public async Task Invalid_risk_percentages_are_rejected()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            RunAsync(Wave(120), FeeSchedule.None, id => new GetHistoricalBacktestQuery(id, FromUtc: FakeCandleFeed.Start, StopLossPercent: 5.0m)));
    }
}
