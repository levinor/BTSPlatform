namespace BTSPlatform.Domain.ValueObjects;

public readonly record struct ConfidenceScore
{
    public decimal Value { get; }

    public ConfidenceScore(decimal value)
    {
        if (value < 0 || value > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Confidence must be between 0 and 1.");
        }

        Value = value;
    }

    public static implicit operator decimal(ConfidenceScore confidence) => confidence.Value;
    public override string ToString() => Value.ToString("0.####");
}