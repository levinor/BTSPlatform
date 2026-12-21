using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Abstractions.MarketData;

/// <summary>
/// Market data for trading decisions. Candle methods only return closed candles: a candle is closed
/// once its close time (open time + timeframe) is at or before <c>nowUtc</c>. The candle still in
/// progress is never returned, so decisions never use prices that can still change.
/// </summary>
public interface ICandleFeed
{
    /// <summary>The latest <paramref name="count"/> closed candles, ascending.</summary>
    Task<IReadOnlyList<Candle>> GetRecentClosedCandlesAsync(
        TradingPair pair,
        Timeframe timeframe,
        int count,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    /// <summary>Closed candles that open within [fromUtc, toUtc], ascending.</summary>
    Task<IReadOnlyList<Candle>> GetClosedCandlesAsync(
        TradingPair pair,
        Timeframe timeframe,
        DateTime fromUtc,
        DateTime toUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    /// <summary>Latest traded price (used for stop checks and to execute decisions live).</summary>
    Task<decimal> GetLatestPriceAsync(TradingPair pair, CancellationToken cancellationToken);
}
