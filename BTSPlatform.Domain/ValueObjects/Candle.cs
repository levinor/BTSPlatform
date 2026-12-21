namespace BTSPlatform.Domain.ValueObjects;

/// <summary>One OHLCV candle, identified by its open time (UTC).</summary>
public sealed record Candle
{
    public Candle(DateTime openTimeUtc, decimal open, decimal high, decimal low, decimal close, decimal volume)
    {
        if (low <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(low), "Prices must be greater than zero.");
        }

        if (high < low)
        {
            throw new ArgumentException("High must be greater than or equal to Low.", nameof(high));
        }

        if (open < low || open > high || close < low || close > high)
        {
            throw new ArgumentException("Open and Close must be between Low and High.", nameof(open));
        }

        if (volume < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(volume), "Volume cannot be negative.");
        }

        OpenTimeUtc = DateTime.SpecifyKind(openTimeUtc, DateTimeKind.Utc);
        Open = open;
        High = high;
        Low = low;
        Close = close;
        Volume = volume;
    }

    public DateTime OpenTimeUtc { get; }
    public decimal Open { get; }
    public decimal High { get; }
    public decimal Low { get; }
    public decimal Close { get; }
    public decimal Volume { get; }
}
