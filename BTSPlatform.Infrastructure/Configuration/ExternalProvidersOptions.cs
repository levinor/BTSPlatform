namespace BTSPlatform.Infrastructure.Configuration;

public sealed class ExternalProvidersOptions
{
    public const string SectionName = "ExternalProviders";

    public string MarketDataProvider { get; init; } = "Binance";
    public string CoinGeckoBaseUrl { get; init; } = "https://api.coingecko.com/api/v3";
    public IReadOnlyDictionary<string, string> CoinGeckoCoinIds { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["BTC"] = "bitcoin"
        };
    public string BinanceBaseUrl { get; init; } = "https://api.binance.com";
    public string CoinbaseBaseUrl { get; init; } = "https://api.exchange.coinbase.com";
    public int CurrentPriceCacheSeconds { get; init; } = 5;
    public int OhlcCacheSeconds { get; init; } = 30;
}