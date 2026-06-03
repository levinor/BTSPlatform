namespace BTSPlatform.Domain.ValueObjects;

public readonly record struct TradingPair(string BaseAsset, string QuoteAsset)
{
    public static TradingPair FromSymbol(string symbol)
    {
        var cleaned = symbol.Trim().ToUpperInvariant();

        if (cleaned.Length < 6)
        {
            throw new ArgumentException("Symbol must follow a standard market pair format, e.g., BTCUSDT.", nameof(symbol));
        }

        var baseAsset = cleaned[..3];
        var quoteAsset = cleaned[3..];
        return new TradingPair(baseAsset, quoteAsset);
    }

    public override string ToString() => $"{BaseAsset}{QuoteAsset}";
}