namespace BTSPlatform.Domain.ValueObjects;

public readonly record struct TradeAmount
{
    public decimal Value { get; }

    public TradeAmount(decimal value)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Amount must be greater than zero.");
        }

        Value = value;
    }

    public static implicit operator decimal(TradeAmount amount) => amount.Value;
    public override string ToString() => Value.ToString("0.########");
}