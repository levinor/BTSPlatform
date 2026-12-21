using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Domain.Services;

public enum ProtectiveExit
{
    None,
    StopLoss,
    TakeProfit
}

/// <summary>
/// Pure risk rules shared by live trading and backtesting: how much to buy and when to exit.
/// </summary>
public static class RiskPolicy
{
    /// <summary>
    /// Quote amount (fee included) to spend on the next buy, or 0 when no buy is allowed:
    /// one order is a fraction of equity, total exposure is capped, and cash is never exceeded.
    /// The minimum-notional check here is only a pre-filter on the fee-inclusive budget; the
    /// authoritative check on the traded notional (fees excluded) is done by
    /// <see cref="TradingSimulation.Buy"/> with <see cref="RiskLimits.MinOrderNotional"/>.
    /// </summary>
    public static decimal CalculateBuyBudget(TradingSimulation simulation, Price marketPrice, RiskLimits limits)
    {
        var equity = simulation.Equity(marketPrice);
        if (equity <= 0)
        {
            return 0m;
        }

        var exposure = simulation.OpenQuantity * marketPrice.Value;
        var exposureRoom = equity * limits.MaxExposureFraction - exposure;
        var budget = Math.Min(equity * limits.OrderSizeFraction, Math.Min(exposureRoom, simulation.CashBalance));

        return budget <= 0 || budget < limits.MinOrderNotional ? 0m : budget;
    }

    /// <summary>
    /// Stop-loss / take-profit check against the average entry price of the open lots.
    /// </summary>
    public static ProtectiveExit EvaluateProtectiveExit(TradingSimulation simulation, Price marketPrice, RiskLimits limits)
    {
        var averageEntry = simulation.AverageEntryPrice;
        if (averageEntry <= 0)
        {
            return ProtectiveExit.None;
        }

        if (marketPrice.Value <= averageEntry * (1 - limits.StopLossPercent))
        {
            return ProtectiveExit.StopLoss;
        }

        if (marketPrice.Value >= averageEntry * (1 + limits.TakeProfitPercent))
        {
            return ProtectiveExit.TakeProfit;
        }

        return ProtectiveExit.None;
    }
}
