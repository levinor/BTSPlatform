using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface ITradingSimulationRepository
{
    Task AddAsync(TradingSimulation simulation, CancellationToken cancellationToken);
    Task<TradingSimulation?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<TradingSimulation?> GetTrackedByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Loads a tracked simulation with its open positions, ready to buy and sell through the aggregate.
    /// </summary>
    Task<TradingSimulation?> GetForTradingAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<TradingSimulation>> ListAsync(CancellationToken cancellationToken);
    Task<IReadOnlyCollection<Guid>> ListIdsByStatusAsync(SimulationStatus status, CancellationToken cancellationToken);
}