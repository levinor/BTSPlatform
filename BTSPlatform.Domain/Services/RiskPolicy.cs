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
    /// Stop-loss / take-profit check against the average entry price of the open lots, over every
    /// price seen since the previous cycle. Returns the kind of exit and its fill price, or null.
    /// <list type="bullet">
    /// <item>The stop is hit when the low reaches the stop level; it fills at the stop level, or at the
    /// open when the price gapped below it. The take-profit mirrors that with the high.</item>
    /// <item>A move that opens beyond a level exits there at the open (a gap): that happened first.</item>
    /// <item>Otherwise, when one move touches both levels the order inside the candle is unknown, so the
    /// stop-loss is assumed (the conservative choice).</item>
    /// <item>Live, the move is a single observed price, so the fill is that price.</item>
    /// </list>
    /// </summary>
    public static ProtectiveExitFill? EvaluateProtectiveExit(TradingSimulation simulation, MarketMove move, RiskLimits limits)
    {
        var averageEntry = simulation.AverageEntryPrice;
        if (averageEntry <= 0)
        {
            return null;
        }

        var stopLevel = averageEntry * (1 - limits.StopLossPercent);
        var takeLevel = averageEntry * (1 + limits.TakeProfitPercent);

        if (move.Open <= stopLevel)
        {
            return new ProtectiveExitFill(ProtectiveExit.StopLoss, new Price(move.Open));
        }

        if (move.Open >= takeLevel)
        {
            return new ProtectiveExitFill(ProtectiveExit.TakeProfit, new Price(move.Open));
        }

        if (move.Low <= stopLevel)
        {
            return new ProtectiveExitFill(ProtectiveExit.StopLoss, new Price(stopLevel));
        }

        if (move.High >= takeLevel)
        {
            return new ProtectiveExitFill(ProtectiveExit.TakeProfit, new Price(takeLevel));
        }

        return null;
    }
}

public sealed record ProtectiveExitFill(ProtectiveExit Kind, Price FillPrice);
