namespace BTSPlatform.Domain.ValueObjects;

/// <summary>
/// Trading costs applied to every execution: the exchange taker fee and an estimated slippage.
/// Both are fractions (0.001 = 0.1 %).
/// </summary>
public readonly record struct FeeSchedule
{
    public decimal TakerFeeRate { get; }
    public decimal SlippageRate { get; }

    public FeeSchedule(decimal takerFeeRate, decimal slippageRate)
    {
        if (takerFeeRate < 0 || takerFeeRate >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(takerFeeRate), "Taker fee rate must be in [0, 1).");
        }

        if (slippageRate < 0 || slippageRate >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(slippageRate), "Slippage rate must be in [0, 1).");
        }

        TakerFeeRate = takerFeeRate;
        SlippageRate = slippageRate;
    }

    public static FeeSchedule None => new(0m, 0m);

    /// <summary>Buying fills slightly above the quoted price.</summary>
    public decimal BuyExecutionPrice(decimal marketPrice) => marketPrice * (1 + SlippageRate);

    /// <summary>Selling fills slightly below the quoted price.</summary>
    public decimal SellExecutionPrice(decimal marketPrice) => marketPrice * (1 - SlippageRate);

    public decimal FeeFor(decimal notional) => notional * TakerFeeRate;
}
