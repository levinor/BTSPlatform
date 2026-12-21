using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.ValueObjects;

namespace BTSPlatform.Application.Abstractions.Trading;

/// <summary>Resolves the trading costs that apply to a simulation.</summary>
public interface IFeeScheduleProvider
{
    Task<FeeSchedule> GetForAsync(TradingSimulation simulation, CancellationToken cancellationToken);
}
