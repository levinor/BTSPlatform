using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface ITradeRepository
{
    Task AddAsync(Trade trade, CancellationToken cancellationToken);
    Task<Trade?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<Trade>> ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken);
}