using BTSPlatform.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace BTSPlatform.Application.Configuration;

/// <summary>
/// Single source of risk settings for live simulation and backtest. Percentages are fractions (0.05 = 5 %).
/// </summary>
public sealed class RiskOptions
{
    public const string SectionName = "Risk";

    /// <summary>Each buy spends this fraction of current equity (fee included).</summary>
    public decimal OrderSizeFraction { get; init; } = 0.25m;

    /// <summary>Maximum fraction of equity held in the base asset.</summary>
    public decimal MaxExposureFraction { get; init; } = 1.0m;

    public decimal StopLossPercent { get; init; } = 0.02m;
    public decimal TakeProfitPercent { get; init; } = 0.04m;

    /// <summary>Buys below this quote amount are skipped (exchanges reject dust orders).</summary>
    public decimal MinOrderNotional { get; init; } = 10m;

    /// <summary>Minimum time between two buys; 60 = at most one buy per hourly candle.</summary>
    public int BuyCooldownMinutes { get; init; } = 60;

    public RiskLimits ToRiskLimits() => new(
        OrderSizeFraction,
        MaxExposureFraction,
        StopLossPercent,
        TakeProfitPercent,
        MinOrderNotional,
        TimeSpan.FromMinutes(BuyCooldownMinutes));
}

/// <summary>Fails application startup when risk settings are out of range, reusing the domain rules.</summary>
public sealed class RiskOptionsValidator : IValidateOptions<RiskOptions>
{
    public ValidateOptionsResult Validate(string? name, RiskOptions options)
    {
        try
        {
            _ = options.ToRiskLimits();
            return ValidateOptionsResult.Success;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return ValidateOptionsResult.Fail($"Invalid '{RiskOptions.SectionName}' configuration: {ex.Message}");
        }
    }
}
