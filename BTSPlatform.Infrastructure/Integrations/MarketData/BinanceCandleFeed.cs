using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using BTSPlatform.Application.Abstractions.MarketData;
using BTSPlatform.Application.Abstractions.Time;
using BTSPlatform.Domain.ValueObjects;
using BTSPlatform.Infrastructure.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Infrastructure.Integrations.MarketData;

/// <summary>
/// Candles from Binance's public klines API (no API key). The candle still in progress is always
/// dropped, so callers only ever see closed candles. Ranges are paginated in blocks of 1000.
/// A candle counts as closed only if it had already closed (plus a small margin for clock drift with
/// the exchange) when the data was fetched: a cached page fetched seconds before a close must never
/// hand out that candle, with its partial prices, as closed to a later caller.
/// The latest price also comes from Binance, so stops and trades use the same market as the candles.
/// </summary>
public sealed class BinanceCandleFeed : ICandleFeed
{
    /// <summary>Binance's maximum candles per request.</summary>
    public const int PageSize = 1000;

    /// <summary>Most closed candles one recent request can return (one page minus the two dropped candles).</summary>
    public const int MaxRecentCandles = PageSize - 2;

    /// <summary>A candle is final only this long after its close time (tolerates small clock differences).</summary>
    public static readonly TimeSpan CloseMargin = TimeSpan.FromSeconds(5);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _memoryCache;
    private readonly BinanceMarketDataProvider _priceProvider;
    private readonly ExternalProvidersOptions _options;
    private readonly IClock _clock;

    public BinanceCandleFeed(
        IHttpClientFactory httpClientFactory,
        IMemoryCache memoryCache,
        BinanceMarketDataProvider priceProvider,
        IOptions<ExternalProvidersOptions> options,
        IClock clock)
    {
        _httpClientFactory = httpClientFactory;
        _memoryCache = memoryCache;
        _priceProvider = priceProvider;
        _options = options.Value;
        _clock = clock;
    }

    public async Task<IReadOnlyList<Candle>> GetRecentClosedCandlesAsync(
        TradingPair pair,
        Timeframe timeframe,
        int count,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (count <= 0 || count > MaxRecentCandles)
        {
            throw new ArgumentOutOfRangeException(nameof(count), $"Count must be between 1 and {MaxRecentCandles}.");
        }

        var symbol = Symbol(pair);

        // Two extra candles: the latest one is usually still in progress, and for a few seconds after a
        // close the one before it is still inside the close margin. Both are dropped, the window stays full.
        var cacheKey = $"binance:recent:{symbol}:{timeframe.Code}:{count}";
        var page = await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(_options.OhlcCacheSeconds);
            var fetchedAtUtc = _clock.UtcNow;
            var candles = await FetchAsync($"api/v3/klines?symbol={symbol}&interval={timeframe.Code}&limit={count + 2}", cancellationToken);
            return new FetchedCandles(candles, fetchedAtUtc);
        });

        return OnlyClosed(page!, timeframe, nowUtc).TakeLast(count).ToArray();
    }

    public async Task<IReadOnlyList<Candle>> GetClosedCandlesAsync(
        TradingPair pair,
        Timeframe timeframe,
        DateTime fromUtc,
        DateTime toUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (fromUtc >= toUtc)
        {
            throw new ArgumentException("fromUtc must be earlier than toUtc.", nameof(fromUtc));
        }

        var symbol = Symbol(pair);
        var cacheKey = $"binance:range:{symbol}:{timeframe.Code}:{fromUtc.Ticks}:{toUtc.Ticks}";
        var fetched = await _memoryCache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(_options.OhlcCacheSeconds);

            var fetchedAtUtc = _clock.UtcNow;
            var result = new List<Candle>();
            var start = new DateTimeOffset(DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
            var end = new DateTimeOffset(DateTime.SpecifyKind(toUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

            while (start <= end)
            {
                var page = await FetchAsync(
                    $"api/v3/klines?symbol={symbol}&interval={timeframe.Code}&startTime={start}&endTime={end}&limit={PageSize}",
                    cancellationToken);
                result.AddRange(page);

                if (page.Count < PageSize)
                {
                    break;
                }

                start = new DateTimeOffset(page[^1].OpenTimeUtc + timeframe.Duration).ToUnixTimeMilliseconds();
            }

            return new FetchedCandles(result, fetchedAtUtc);
        });

        return OnlyClosed(fetched!, timeframe, nowUtc)
            .Where(x => x.OpenTimeUtc >= fromUtc && x.OpenTimeUtc <= toUtc)
            .ToArray();
    }

    public Task<decimal> GetLatestPriceAsync(TradingPair pair, CancellationToken cancellationToken) =>
        _priceProvider.GetLatestPriceAsync(pair.ToString(), cancellationToken);

    /// <summary>
    /// Closed = closed (with margin) both for the caller (<paramref name="nowUtc"/>) and at fetch time,
    /// so the prices of a returned candle are final.
    /// </summary>
    private static IEnumerable<Candle> OnlyClosed(FetchedCandles fetched, Timeframe timeframe, DateTime nowUtc)
    {
        var cutoff = (nowUtc < fetched.FetchedAtUtc ? nowUtc : fetched.FetchedAtUtc) - CloseMargin;
        return fetched.Candles
            .Where(x => timeframe.CloseTimeOf(x.OpenTimeUtc) <= cutoff)
            .GroupBy(x => x.OpenTimeUtc)
            .Select(g => g.First())
            .OrderBy(x => x.OpenTimeUtc);
    }

    private async Task<List<Candle>> FetchAsync(string uri, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("BinanceMarketData");
        var rows = await client.GetFromJsonAsync<List<List<JsonElement>>>(uri, cancellationToken) ?? [];

        return rows
            .Where(x => x.Count >= 6)
            .Select(row => new Candle(
                DateTimeOffset.FromUnixTimeMilliseconds(ParseInt64(row[0])).UtcDateTime,
                ParseDecimal(row[1]),
                ParseDecimal(row[2]),
                ParseDecimal(row[3]),
                ParseDecimal(row[4]),
                ParseDecimal(row[5])))
            .ToList();
    }

    private static string Symbol(TradingPair pair) => pair.ToString().ToUpperInvariant();

    private static long ParseInt64(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : long.Parse(value.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture);

    private static decimal ParseDecimal(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)
            ? number
            : decimal.Parse(value.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture);
}

/// <summary>A page of candles and the moment it was fetched (decides which candles were final).</summary>
internal sealed record FetchedCandles(IReadOnlyList<Candle> Candles, DateTime FetchedAtUtc);
