namespace BTSPlatform.Domain.ValueObjects;

public readonly record struct Price
{
    public decimal Value { get; }

    public Price(decimal value)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Price must be greater than zero.");
        }

        Value = value;
    }

    public static implicit operator decimal(Price price) => price.Value;
    public override string ToString() => Value.ToString("0.########");
}