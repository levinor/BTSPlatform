using BTSPlatform.Application.Abstractions.Trading;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Services;

/// <summary>Paper broker: fills immediately at the given price, with the simulation's fees and slippage.</summary>
public sealed class SimulatedBroker : IBroker
{
    private readonly IFeeScheduleProvider _feeScheduleProvider;

    public SimulatedBroker(IFeeScheduleProvider feeScheduleProvider)
    {
        _feeScheduleProvider = feeScheduleProvider;
    }

    public async Task<BuyResult?> BuyAsync(
        TradingSimulation simulation,
        Price marketPrice,
        decimal quoteBudget,
        decimal minNotional,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var fees = await _feeScheduleProvider.GetForAsync(simulation, cancellationToken);
        return simulation.Buy(marketPrice, quoteBudget, fees, nowUtc, minNotional);
    }

    public async Task<Trade?> SellAllAsync(
        TradingSimulation simulation,
        Price marketPrice,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (simulation.OpenPositions.Count == 0)
        {
            return null;
        }

        var fees = await _feeScheduleProvider.GetForAsync(simulation, cancellationToken);
        return simulation.CloseAllPositions(marketPrice, fees, nowUtc);
    }
}
