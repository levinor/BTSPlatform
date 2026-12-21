namespace BTSPlatform.Domain.ValueObjects;

/// <summary>
/// Prices seen since the previous cycle, used to check stop-loss / take-profit.
/// Live: a single observed price (open = low = high = last). Backtest: the whole candle range,
/// so a stop is hit when the candle's low touches it even if it closes higher.
/// </summary>
public sealed record MarketMove
{
    private MarketMove(decimal open, decimal low, decimal high, decimal last)
    {
        if (low <= 0 || high < low || open < low || open > high || last < low || last > high)
        {
            throw new ArgumentException("Invalid market move: prices must be positive and within [low, high].");
        }

        Open = open;
        Low = low;
        High = high;
        Last = last;
    }

    public decimal Open { get; }
    public decimal Low { get; }
    public decimal High { get; }

    /// <summary>Latest price: where decisions taken in this cycle are executed.</summary>
    public decimal Last { get; }

    public static MarketMove AtPrice(decimal price) => new(price, price, price, price);

    public static MarketMove FromCandle(Candle candle) => new(candle.Open, candle.Low, candle.High, candle.Close);
}
