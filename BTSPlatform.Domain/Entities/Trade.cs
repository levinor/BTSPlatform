using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

/// <summary>
/// An executed order. Created only through <see cref="TradingSimulation"/>.
/// </summary>
public sealed class Trade
{
    private Trade()
    {
    }

    public Guid Id { get; private set; }
    public TradeType Type { get; private set; }
    public TradeAmount Amount { get; private set; }

    /// <summary>Effective execution price, slippage included.</summary>
    public Price Price { get; private set; }

    /// <summary>Exchange fee paid in quote currency.</summary>
    public decimal Fee { get; private set; }

    public DateTime Timestamp { get; private set; }
    public TradeStatus Status { get; private set; }
    public Guid TradingSimulationId { get; private set; }
    public TradingSimulation? TradingSimulation { get; private set; }

    /// <summary>Creates a trade that is already filled (closed).</summary>
    internal static Trade CreateFilled(
        Guid tradingSimulationId,
        TradeType type,
        TradeAmount amount,
        Price price,
        decimal fee,
        DateTime timestamp)
    {
        if (fee < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fee), "Fee cannot be negative.");
        }

        return new Trade
        {
            Id = Guid.NewGuid(),
            TradingSimulationId = tradingSimulationId,
            Type = type,
            Amount = amount,
            Price = price,
            Fee = fee,
            Timestamp = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc),
            Status = TradeStatus.Closed
        };
    }
}
