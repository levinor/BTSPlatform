using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.MarketData;

public sealed class CoinGeckoMarketDataProvider : IMarketDataProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _memoryCache;
    private readonly ExternalProvidersOptions _options;

    public CoinGeckoMarketDataProvider(
        IHttpClientFactory httpClientFactory,
        IMemoryCache memoryCache,
        IOptions<ExternalProvidersOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _memoryCache = memoryCache;
        _options = options.Value;
    }

    public async Task<decimal> GetLatestPriceAsync(string symbol, CancellationToken cancellationToken)
    {
        var (coinId, vsCurrency) = ResolveCoinAndQuote(symbol);
        var cacheKey = $"coingecko:price:{coinId}:{vsCurrency}";
        var staleCacheKey = $"{cacheKey}:stale";

        if (_memoryCache.TryGetValue(cacheKey, out decimal cachedPrice))
        {
            return cachedPrice;
        }

        if (_memoryCache.TryGetValue(staleCacheKey, out decimal stalePrice))
        {
            try
            {
                var refreshedPrice = await FetchLatestPriceAsync(coinId, vsCurrency, cancellationToken);
                CacheLatestPrice(cacheKey, staleCacheKey, refreshedPrice);
                return refreshedPrice;
            }
            catch (HttpRequestException)
            {
                return stalePrice;
            }
        }

        var fetchedPrice = await FetchLatestPriceAsync(coinId, vsCurrency, cancellationToken);
        CacheLatestPrice(cacheKey, staleCacheKey, fetchedPrice);
        return fetchedPrice;
    }

    private async Task<decimal> FetchLatestPriceAsync(string coinId, string vsCurrency, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("CoinGecko");
        var uri = $"simple/price?ids={coinId}&vs_currencies={vsCurrency}";
        var response = await client.GetFromJsonAsync<Dictionary<string, Dictionary<string, decimal>>>(uri, cancellationToken)
            ?? throw new InvalidOperationException("CoinGecko latest price response was empty.");

        if (!response.TryGetValue(coinId, out var quoteMap) ||
            !quoteMap.TryGetValue(vsCurrency, out var price))
        {
            throw new InvalidOperationException($"CoinGecko price not found for coin '{coinId}' and currency '{vsCurrency}'.");
        }

        return price;
    }

    private void CacheLatestPrice(string cacheKey, string staleCacheKey, decimal price)
    {
        _memoryCache.Set(cacheKey, price, TimeSpan.FromSeconds(_options.CurrentPriceCacheSeconds));
        _memoryCache.Set(staleCacheKey, price, TimeSpan.FromMinutes(10));
    }

    public async Task<IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>> GetHistoricalOhlcAsync(
        Guid tradingSimulationId,
        string symbol,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        if (fromUtc >= toUtc)
        {
            throw new ArgumentException("fromUtc must be earlier than toUtc.", nameof(fromUtc));
        }

        var (coinId, vsCurrency) = ResolveCoinAndQuote(symbol);
        var normalizedFrom = DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc);
        var normalizedTo = DateTime.SpecifyKind(toUtc, DateTimeKind.Utc);
        var days = ResolveSupportedDays(normalizedFrom, normalizedTo);

        var cacheKey = $"coingecko:ohlc:{coinId}:{vsCurrency}:{days}:{tradingSimulationId}:{normalizedFrom:yyyyMMddHH}:{normalizedTo:yyyyMMddHH}";

        return await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(_options.OhlcCacheSeconds);

            var client = _httpClientFactory.CreateClient("CoinGecko");
            var ohlcUri = $"coins/{coinId}/ohlc?vs_currency={vsCurrency}&days={days}";
            var rawOhlc = await client.GetFromJsonAsync<List<List<decimal>>>(ohlcUri, cancellationToken)
                ?? [];

            var volumeByTimestamp = await GetVolumeMapAsync(client, coinId, vsCurrency, normalizedFrom, normalizedTo, cancellationToken);

            var mapped = rawOhlc
                .Where(x => x.Count >= 5)
                .Select(x =>
                {
                    var timestamp = DateTimeOffset.FromUnixTimeMilliseconds((long)x[0]).UtcDateTime;
                    return new
                    {
                        Timestamp = timestamp,
                        Open = x[1],
                        High = x[2],
                        Low = x[3],
                        Close = x[4],
                        Volume = ResolveVolume(volumeByTimestamp, timestamp)
                    };
                })
                .Where(x => x.Timestamp >= normalizedFrom && x.Timestamp <= normalizedTo)
                .OrderBy(x => x.Timestamp)
                .Select(x => BTSPlatform.Domain.Entities.MarketData.Create(
                    tradingSimulationId,
                    x.Timestamp,
                    new Price(x.Open),
                    new Price(x.Close),
                    new Price(x.High),
                    new Price(x.Low),
                    x.Volume))
                .ToArray();

            return (IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>)mapped;
        }) ?? Array.Empty<BTSPlatform.Domain.Entities.MarketData>();
    }

    private static async Task<Dictionary<long, decimal>> GetVolumeMapAsync(
        HttpClient client,
        string coinId,
        string vsCurrency,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        var fromUnix = new DateTimeOffset(fromUtc).ToUnixTimeSeconds();
        var toUnix = new DateTimeOffset(toUtc).ToUnixTimeSeconds();
        var uri = $"coins/{coinId}/market_chart/range?vs_currency={vsCurrency}&from={fromUnix.ToString(CultureInfo.InvariantCulture)}&to={toUnix.ToString(CultureInfo.InvariantCulture)}";

        var marketChart = await client.GetFromJsonAsync<CoinGeckoMarketChartRangeResponse>(uri, cancellationToken);
        var volumeEntries = marketChart?.TotalVolumes ?? [];

        var result = new Dictionary<long, decimal>();
        foreach (var entry in volumeEntries.Where(x => x.Count >= 2))
        {
            result[(long)entry[0]] = entry[1];
        }

        return result;
    }

    private static decimal ResolveVolume(IReadOnlyDictionary<long, decimal> volumeMap, DateTime timestamp)
    {
        var targetMs = new DateTimeOffset(timestamp).ToUnixTimeMilliseconds();
        if (volumeMap.TryGetValue(targetMs, out var exact))
        {
            return exact;
        }

        // Fallback for minor bucket mismatch between OHLC and range endpoints.
        var nearest = volumeMap.OrderBy(x => Math.Abs(x.Key - targetMs)).FirstOrDefault();
        return nearest.Value;
    }

    private static int ResolveSupportedDays(DateTime fromUtc, DateTime toUtc)
    {
        var totalDays = Math.Max(1, (int)Math.Ceiling((toUtc - fromUtc).TotalDays));
        var supported = new[] { 1, 7, 14, 30, 90, 180, 365 };

        foreach (var value in supported)
        {
            if (totalDays <= value)
            {
                return value;
            }
        }

        return 365;
    }

    private (string CoinId, string VsCurrency) ResolveCoinAndQuote(string symbol)
    {
        var pair = TradingPair.FromSymbol(symbol);

        if (!_options.CoinGeckoCoinIds.TryGetValue(pair.BaseAsset, out var coinId))
        {
            throw new NotSupportedException($"CoinGecko mapping is not configured for base asset '{pair.BaseAsset}'.");
        }

        var vsCurrency = pair.QuoteAsset.Equals("USDT", StringComparison.OrdinalIgnoreCase)
            ? "usd"
            : pair.QuoteAsset.ToLowerInvariant();

        return (coinId, vsCurrency);
    }

    private sealed class CoinGeckoMarketChartRangeResponse
    {
        [JsonPropertyName("total_volumes")]
        public List<List<decimal>> TotalVolumes { get; init; } = [];
    }
}