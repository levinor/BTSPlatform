using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Abstractions.Trading;

/// <summary>
/// Executes orders for a simulation. The paper implementation fills immediately through the
/// <see cref="TradingSimulation"/> aggregate (fees and cash rules included); a real exchange broker
/// would place the order and then record the fill the same way.
/// </summary>
public interface IBroker
{
    /// <summary>Buys for up to <paramref name="quoteBudget"/> (fee included); null when the order would be too small.</summary>
    Task<BuyResult?> BuyAsync(
        TradingSimulation simulation,
        Price marketPrice,
        decimal quoteBudget,
        decimal minNotional,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    /// <summary>Sells every open lot; null when there is nothing to sell.</summary>
    Task<Trade?> SellAllAsync(
        TradingSimulation simulation,
        Price marketPrice,
        DateTime nowUtc,
        CancellationToken cancellationToken);
}
