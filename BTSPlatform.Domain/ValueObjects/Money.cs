namespace BTSPlatform.Domain.ValueObjects;

/// <summary>
/// Rounding rules for persisted amounts (numeric(18,8)). Rounding is always conservative:
/// costs round up, proceeds and quantities round down, so the account never ends up with
/// more than it really has, and in-memory values equal what the database stores.
/// </summary>
public static class Money
{
    public const int Scale = 8;

    /// <summary>Smallest representable amount (1e-8).</summary>
    public const decimal Step = 0.00000001m;

    public static decimal RoundDown(decimal value) => Math.Round(value, Scale, MidpointRounding.ToZero);

    public static decimal RoundUp(decimal value) => Math.Round(value, Scale, MidpointRounding.ToPositiveInfinity);
}
