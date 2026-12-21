using System.Net;
using System.Text;
using System.Web;
using BTSPlatform.Application.Abstractions.Time;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using BTSPlatform.Infrastructure.Integrations.MarketData;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Tests;

public sealed class BinanceCandleFeedTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TradingPair Btc = TradingPair.FromSymbol("BTCUSDT");

    /// <summary>Fake exchange with one 4h candle every 4 hours, honouring startTime/endTime/limit like Binance.</summary>
    private sealed class FakeBinance(int totalCandles, DateTime? firstOpen = null) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var limit = int.Parse(query["limit"]!);
            var startMs = query["startTime"] is { } s ? long.Parse(s) : (long?)null;
            var endMs = query["endTime"] is { } e ? long.Parse(e) : (long?)null;

            var all = Enumerable.Range(0, totalCandles)
                .Select(i => new DateTimeOffset((firstOpen ?? Start).AddHours(4 * i)).ToUnixTimeMilliseconds());
            var selected = startMs is null
                ? all.TakeLast(limit)
                : all.Where(t => t >= startMs && t <= endMs).Take(limit);

            var json = "[" + string.Join(",", selected.Select(t => $"[{t},\"100\",\"110\",\"90\",\"105\",\"1\"]")) + "]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }

    /// <summary>Time at which the feed fetches. Defaults to long after the test data, so only the caller's time matters.</summary>
    private sealed class SettableClock : IClock
    {
        public DateTime UtcNow { get; set; } = new(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private static (BinanceCandleFeed Feed, FakeBinance Exchange) Feed(int totalCandles, DateTime? firstOpen = null, IClock? clock = null)
    {
        var exchange = new FakeBinance(totalCandles, firstOpen);
        var clients = new SingleClientFactory(new HttpClient(exchange) { BaseAddress = new Uri("https://binance.test/") });
        var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new ExternalProvidersOptions());
        var feed = new BinanceCandleFeed(clients, cache, new BinanceMarketDataProvider(clients, cache, options), options, clock ?? new SettableClock());
        return (feed, exchange);
    }

    [Fact]
    public async Task Recent_candles_never_include_the_candle_still_in_progress()
    {
        var (feed, _) = Feed(totalCandles: 10);

        // Candle 9 opened at +36h and closes at +40h: at +38h it is still in progress.
        var candles = await feed.GetRecentClosedCandlesAsync(Btc, Timeframe.FourHours, 5, Start.AddHours(38), CancellationToken.None);

        Assert.Equal(5, candles.Count);
        Assert.Equal(Start.AddHours(32), candles[^1].OpenTimeUtc);   // candle 8, closed at +36h
        Assert.All(candles, c => Assert.True(Timeframe.FourHours.CloseTimeOf(c.OpenTimeUtc) <= Start.AddHours(38)));
    }

    [Fact]
    public async Task A_candle_counts_as_closed_a_few_seconds_after_its_close_time()
    {
        var (feed, _) = Feed(totalCandles: 10);
        var closeOfCandle9 = Start.AddHours(40);

        var atClose = await feed.GetRecentClosedCandlesAsync(Btc, Timeframe.FourHours, 5, closeOfCandle9, CancellationToken.None);
        var afterMargin = await feed.GetRecentClosedCandlesAsync(Btc, Timeframe.FourHours, 5, closeOfCandle9 + BinanceCandleFeed.CloseMargin, CancellationToken.None);

        Assert.Equal(Start.AddHours(32), atClose[^1].OpenTimeUtc);       // clock drift margin
        Assert.Equal(Start.AddHours(36), afterMargin[^1].OpenTimeUtc);   // candle 9 is final
    }

    [Fact]
    public async Task The_window_stays_full_during_the_close_margin()
    {
        var (feed, _) = Feed(totalCandles: 10);

        // 2 s after candle 8 closed: candle 9 has just opened and candle 8 is still inside the margin.
        var candles = await feed.GetRecentClosedCandlesAsync(Btc, Timeframe.FourHours, 5, Start.AddHours(36).AddSeconds(2), CancellationToken.None);

        Assert.Equal(5, candles.Count);
        Assert.Equal(Start.AddHours(28), candles[^1].OpenTimeUtc);   // candle 7
    }

    [Fact]
    public async Task Long_ranges_are_paginated_beyond_one_thousand_candles()
    {
        var (feed, exchange) = Feed(totalCandles: 2_500);
        var to = Start.AddHours(4 * 2_499);

        var candles = await feed.GetClosedCandlesAsync(
            Btc, Timeframe.FourHours, Start, to, to.AddHours(5), CancellationToken.None);

        Assert.Equal(2_500, candles.Count);
        Assert.Equal(3, exchange.Requests);
        Assert.Equal(candles.Count, candles.Select(x => x.OpenTimeUtc).Distinct().Count());
        Assert.True(candles.Zip(candles.Skip(1)).All(p => p.First.OpenTimeUtc < p.Second.OpenTimeUtc));
    }

    [Fact]
    public async Task A_cached_page_never_turns_a_candle_that_was_in_progress_into_a_closed_one()
    {
        // Reviewer's scenario: one simulation fetches seconds before a candle closes, another reads the
        // cache just after the close. The second must not get that candle with its partial prices.
        var lastOpen = Start.AddHours(36);                                // candle 9, closes at +40h
        var clock = new SettableClock { UtcNow = lastOpen.AddHours(4).AddSeconds(-10) };
        var (feed, exchange) = Feed(totalCandles: 10, clock: clock);

        var first = await feed.GetRecentClosedCandlesAsync(Btc, Timeframe.FourHours, 5, clock.UtcNow, CancellationToken.None);
        var later = await feed.GetRecentClosedCandlesAsync(Btc, Timeframe.FourHours, 5, lastOpen.AddHours(4).AddMinutes(1), CancellationToken.None);

        Assert.Equal(1, exchange.Requests);                               // the second call hit the cache
        Assert.DoesNotContain(first, c => c.OpenTimeUtc == lastOpen);
        Assert.DoesNotContain(later, c => c.OpenTimeUtc == lastOpen);
    }
}
