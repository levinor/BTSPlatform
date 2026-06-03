using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface ITradingSimulationRepository
{
    Task AddAsync(TradingSimulation simulation, CancellationToken cancellationToken);
    Task<TradingSimulation?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<TradingSimulation>> ListAsync(CancellationToken cancellationToken);
}