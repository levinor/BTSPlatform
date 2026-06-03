using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

public sealed class Trade
{
    private Trade()
    {
    }

    public Guid Id { get; private set; }
    public TradeType Type { get; private set; }
    public TradeAmount Amount { get; private set; }
    public Price Price { get; private set; }
    public DateTime Timestamp { get; private set; }
    public TradeStatus Status { get; private set; }
    public Guid TradingSimulationId { get; private set; }
    public TradingSimulation? TradingSimulation { get; private set; }

    public static Trade Create(Guid tradingSimulationId, TradeType type, TradeAmount amount, Price price, DateTime timestamp)
    {
        return new Trade
        {
            Id = Guid.NewGuid(),
            TradingSimulationId = tradingSimulationId,
            Type = type,
            Amount = amount,
            Price = price,
            Timestamp = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc),
            Status = TradeStatus.Open
        };
    }

    public void Close()
    {
        if (Status == TradeStatus.Closed)
        {
            throw new InvalidOperationException("Trade is already closed.");
        }

        Status = TradeStatus.Closed;
    }
}