using System.Net;
using System.Text;
using BTSPlatform.Infrastructure.Configuration;
using BTSPlatform.Infrastructure.Integrations.MarketData;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Tests;

public sealed class BinanceMarketDataProviderTests
{
    [Fact]
    public async Task Cached_candles_are_handed_out_as_fresh_entities_for_each_simulation()
    {
        // Regression: the cache used to return the first caller's entities (with its TradingSimulationId)
        // to every other simulation asking for the same window.
        var handler = new KlinesHandler();
        var provider = new BinanceMarketDataProvider(
            new SingleClientFactory(new HttpClient(handler) { BaseAddress = new Uri("https://binance.test/") }),
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new ExternalProvidersOptions()));

        var from = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
        var to = from.AddHours(2);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var forFirst = await provider.GetHistoricalOhlcAsync(first, "BTCUSDT", from, to, CancellationToken.None);
        var forSecond = await provider.GetHistoricalOhlcAsync(second, "BTCUSDT", from, to, CancellationToken.None);

        Assert.Equal(1, handler.Calls);                       // still served from the cache
        Assert.Equal(2, forFirst.Count);
        Assert.All(forFirst, x => Assert.Equal(first, x.TradingSimulationId));
        Assert.All(forSecond, x => Assert.Equal(second, x.TradingSimulationId));
        Assert.Empty(forFirst.Select(x => x.Id).Intersect(forSecond.Select(x => x.Id)));
        Assert.Equal(forFirst.Select(x => x.Close.Value), forSecond.Select(x => x.Close.Value));
    }

    private sealed class KlinesHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            var t1 = t0 + 60_000;
            var json = $"[[{t0},\"100.0\",\"110.0\",\"90.0\",\"105.0\",\"1.5\"],[{t1},\"105.0\",\"115.0\",\"100.0\",\"112.0\",\"2.0\"]]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
