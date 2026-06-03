using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

public sealed class MarketData
{
    private MarketData()
    {
    }

    public Guid Id { get; private set; }
    public Guid TradingSimulationId { get; private set; }
    public TradingSimulation? TradingSimulation { get; private set; }
    public DateTime Timestamp { get; private set; }
    public Price Open { get; private set; }
    public Price Close { get; private set; }
    public Price High { get; private set; }
    public Price Low { get; private set; }
    public decimal Volume { get; private set; }

    public static MarketData Create(Guid tradingSimulationId, DateTime timestamp, Price open, Price close, Price high, Price low, decimal volume)
    {
        if (high.Value < low.Value)
        {
            throw new ArgumentException("High must be greater than or equal to Low.", nameof(high));
        }

        if (open.Value > high.Value || open.Value < low.Value)
        {
            throw new ArgumentException("Open must be between Low and High.", nameof(open));
        }

        if (close.Value > high.Value || close.Value < low.Value)
        {
            throw new ArgumentException("Close must be between Low and High.", nameof(close));
        }

        if (volume < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(volume), "Volume cannot be negative.");
        }

        return new MarketData
        {
            Id = Guid.NewGuid(),
            TradingSimulationId = tradingSimulationId,
            Timestamp = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc),
            Open = open,
            Close = close,
            High = high,
            Low = low,
            Volume = volume
        };
    }
}