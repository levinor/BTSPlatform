using BTSPlatform.Domain.Enums;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Entities;

/// <summary>
/// A long lot of the base asset. Created and closed only through <see cref="TradingSimulation"/>,
/// which keeps cash and fees consistent.
/// </summary>
public sealed class Position
{
    private Position()
    {
    }

    public Guid Id { get; private set; }
    public Price OpenPrice { get; private set; }
    public Price? ClosePrice { get; private set; }
    public TradeAmount Amount { get; private set; }

    /// <summary>Net profit or loss in quote currency, after entry and exit fees.</summary>
    public decimal ProfitLoss { get; private set; }

    public decimal EntryFee { get; private set; }
    public decimal ExitFee { get; private set; }
    public PositionStatus Status { get; private set; }
    public Guid TradingSimulationId { get; private set; }
    public TradingSimulation? TradingSimulation { get; private set; }

    /// <summary>Quote currency paid to open the lot: notional (rounded as when bought) plus entry fee.</summary>
    public decimal CostBasis => EntryNotional + EntryFee;

    /// <summary>Notional paid at entry; same rounding the aggregate used when buying.</summary>
    public decimal EntryNotional => Money.RoundUp(OpenPrice.Value * Amount.Value);

    internal static Position Open(Guid tradingSimulationId, Price openPrice, TradeAmount amount, decimal entryFee)
    {
        if (entryFee < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(entryFee), "Entry fee cannot be negative.");
        }

        return new Position
        {
            Id = Guid.NewGuid(),
            TradingSimulationId = tradingSimulationId,
            OpenPrice = openPrice,
            Amount = amount,
            EntryFee = entryFee,
            ProfitLoss = 0,
            Status = PositionStatus.Open
        };
    }

    /// <param name="closePrice">Effective execution price.</param>
    /// <param name="proceeds">Quote currency received before the exit fee.</param>
    /// <param name="exitFee">Fee paid on exit.</param>
    internal void Close(Price closePrice, decimal proceeds, decimal exitFee)
    {
        if (Status == PositionStatus.Closed)
        {
            throw new InvalidOperationException("Position is already closed.");
        }

        if (exitFee < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(exitFee), "Exit fee cannot be negative.");
        }

        ClosePrice = closePrice;
        ExitFee = exitFee;
        ProfitLoss = proceeds - exitFee - CostBasis;
        Status = PositionStatus.Closed;
    }
}
