namespace BTSPlatform.Domain.ValueObjects;

/// <summary>
/// Risk rules for a simulation. All percentages are fractions (0.05 = 5 %).
/// </summary>
public sealed record RiskLimits
{
    public decimal OrderSizeFraction { get; }
    public decimal MaxExposureFraction { get; }
    public decimal StopLossPercent { get; }
    public decimal TakeProfitPercent { get; }
    public decimal MinOrderNotional { get; }
    public TimeSpan BuyCooldown { get; }

    public RiskLimits(
        decimal orderSizeFraction,
        decimal maxExposureFraction,
        decimal stopLossPercent,
        decimal takeProfitPercent,
        decimal minOrderNotional,
        TimeSpan buyCooldown)
    {
        if (orderSizeFraction <= 0 || orderSizeFraction > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(orderSizeFraction), "Order size fraction must be in (0, 1].");
        }

        if (maxExposureFraction <= 0 || maxExposureFraction > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExposureFraction), "Max exposure fraction must be in (0, 1].");
        }

        if (stopLossPercent <= 0 || stopLossPercent >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(stopLossPercent), "Stop-loss percent must be in (0, 1).");
        }

        if (takeProfitPercent <= 0 || takeProfitPercent >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(takeProfitPercent), "Take-profit percent must be in (0, 1).");
        }

        if (minOrderNotional < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minOrderNotional), "Minimum order notional cannot be negative.");
        }

        if (buyCooldown < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(buyCooldown), "Buy cooldown cannot be negative.");
        }

        OrderSizeFraction = orderSizeFraction;
        MaxExposureFraction = maxExposureFraction;
        StopLossPercent = stopLossPercent;
        TakeProfitPercent = takeProfitPercent;
        MinOrderNotional = minOrderNotional;
        BuyCooldown = buyCooldown;
    }
}
