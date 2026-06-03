using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Trading;

public interface ITradingDecisionEngine
{
    Task<Signal> GenerateSignalAsync(TradingSimulation simulation, CancellationToken cancellationToken);
}