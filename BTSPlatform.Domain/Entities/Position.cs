using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

public sealed class Position
{
    private Position()
    {
    }

    public Guid Id { get; private set; }
    public Price OpenPrice { get; private set; }
    public Price? ClosePrice { get; private set; }
    public TradeAmount Amount { get; private set; }
    public decimal ProfitLoss { get; private set; }
    public PositionStatus Status { get; private set; }
    public Guid TradingSimulationId { get; private set; }
    public TradingSimulation? TradingSimulation { get; private set; }

    public static Position Open(Guid tradingSimulationId, Price openPrice, TradeAmount amount)
    {
        return new Position
        {
            Id = Guid.NewGuid(),
            TradingSimulationId = tradingSimulationId,
            OpenPrice = openPrice,
            Amount = amount,
            ProfitLoss = 0,
            Status = PositionStatus.Open
        };
    }

    public void Close(Price closePrice)
    {
        if (Status == PositionStatus.Closed)
        {
            throw new InvalidOperationException("Position is already closed.");
        }

        ClosePrice = closePrice;
        ProfitLoss = (closePrice.Value - OpenPrice.Value) * Amount.Value;
        Status = PositionStatus.Closed;
    }
}