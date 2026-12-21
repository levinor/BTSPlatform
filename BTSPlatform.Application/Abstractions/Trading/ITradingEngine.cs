using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Trading;

public interface ITradingEngine
{
    Task StartAsync(TradingSimulation simulation, CancellationToken cancellationToken);
    Task ExecuteCycleAsync(TradingSimulation simulation, CancellationToken cancellationToken);
}