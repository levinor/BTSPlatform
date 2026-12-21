using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.MarketData;

public sealed class BinanceMarketDataProvider : IMarketDataProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _memoryCache;
    private readonly ExternalProvidersOptions _options;

    public BinanceMarketDataProvider(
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
        var normalizedSymbol = NormalizeSymbol(symbol);
        var cacheKey = $"binance:price:{normalizedSymbol}";

        return await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(_options.CurrentPriceCacheSeconds);

            var client = _httpClientFactory.CreateClient("BinanceMarketData");
            var response = await client.GetFromJsonAsync<BinanceTickerPriceResponse>(
                $"api/v3/ticker/price?symbol={normalizedSymbol}",
                cancellationToken)
                ?? throw new InvalidOperationException("Binance latest price response was empty.");

            if (!decimal.TryParse(response.Price, NumberStyles.Any, CultureInfo.InvariantCulture, out var price))
            {
                throw new InvalidOperationException($"Binance latest price '{response.Price}' is invalid.");
            }

            return price;
        });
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

        var normalizedSymbol = NormalizeSymbol(symbol);
        var normalizedFrom = DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc);
        var normalizedTo = DateTime.SpecifyKind(toUtc, DateTimeKind.Utc);
        var interval = ResolveInterval(normalizedFrom, normalizedTo);
        var limit = ResolveLimit(normalizedFrom, normalizedTo, interval);
        var cacheKey = $"binance:klines:{normalizedSymbol}:{interval}:{limit}:{normalizedFrom:yyyyMMddHHmm}:{normalizedTo:yyyyMMddHHmm}";

        // The cache holds raw candles shared by every caller; entities are created per call so each
        // simulation gets its own TradingSimulationId and entity ids (never another caller's instances).
        var klines = await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(_options.OhlcCacheSeconds);

            var client = _httpClientFactory.CreateClient("BinanceMarketData");
            var startTime = new DateTimeOffset(normalizedFrom).ToUnixTimeMilliseconds();
            var endTime = new DateTimeOffset(normalizedTo).ToUnixTimeMilliseconds();
            var uri = $"api/v3/klines?symbol={normalizedSymbol}&interval={interval}&startTime={startTime}&endTime={endTime}&limit={limit}";

            var raw = await client.GetFromJsonAsync<List<List<JsonElement>>>(uri, cancellationToken)
                ?? [];

            return raw
                .Where(x => x.Count >= 6)
                .Select(ParseKline)
                .Where(x => x.OpenTimeUtc >= normalizedFrom && x.OpenTimeUtc <= normalizedTo)
                .OrderBy(x => x.OpenTimeUtc)
                .ToArray();
        }) ?? [];

        return klines
            .Select(x => BTSPlatform.Domain.Entities.MarketData.Create(
                tradingSimulationId,
                x.OpenTimeUtc,
                new Price(x.Open),
                new Price(x.Close),
                new Price(x.High),
                new Price(x.Low),
                x.Volume))
            .ToArray();
    }

    private static Kline ParseKline(IReadOnlyList<JsonElement> row) => new(
        DateTimeOffset.FromUnixTimeMilliseconds(ParseInt64(row[0])).UtcDateTime,
        ParseDecimal(row[1]),
        ParseDecimal(row[2]),
        ParseDecimal(row[3]),
        ParseDecimal(row[4]),
        ParseDecimal(row[5]));

    private sealed record Kline(DateTime OpenTimeUtc, decimal Open, decimal High, decimal Low, decimal Close, decimal Volume);

    private static long ParseInt64(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var numericValue))
        {
            return numericValue;
        }

        var text = value.ToString();
        if (long.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException($"Binance integer value '{text}' is invalid.");
    }

    private static decimal ParseDecimal(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var numericValue))
        {
            return numericValue;
        }

        var text = value.ToString();

        if (!decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new InvalidOperationException($"Binance numeric value '{text}' is invalid.");
        }

        return parsed;
    }

    private static string NormalizeSymbol(string symbol)
    {
        var pair = TradingPair.FromSymbol(symbol);
        return pair.ToString().ToUpperInvariant();
    }

    private static string ResolveInterval(DateTime fromUtc, DateTime toUtc)
    {
        var duration = toUtc - fromUtc;
        if (duration <= TimeSpan.FromHours(6))
        {
            return "1m";
        }

        if (duration <= TimeSpan.FromDays(2))
        {
            return "5m";
        }

        if (duration <= TimeSpan.FromDays(7))
        {
            return "15m";
        }

        if (duration <= TimeSpan.FromDays(30))
        {
            return "1h";
        }

        return "4h";
    }

    private static int ResolveLimit(DateTime fromUtc, DateTime toUtc, string interval)
    {
        var duration = toUtc - fromUtc;
        var bucket = interval switch
        {
            "1m" => TimeSpan.FromMinutes(1),
            "5m" => TimeSpan.FromMinutes(5),
            "15m" => TimeSpan.FromMinutes(15),
            "1h" => TimeSpan.FromHours(1),
            _ => TimeSpan.FromHours(4),
        };

        return Math.Clamp((int)Math.Ceiling(duration / bucket) + 2, 1, 1000);
    }

    private sealed class BinanceTickerPriceResponse
    {
        public string Symbol { get; init; } = string.Empty;
        public string Price { get; init; } = string.Empty;
    }
}