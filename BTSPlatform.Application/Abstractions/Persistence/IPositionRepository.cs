using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface IPositionRepository
{
    Task AddAsync(Position position, CancellationToken cancellationToken);
    Task<Position?> GetOldestOpenBySimulationAsync(Guid simulationId, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<Position>> ListOpenBySimulationAsync(Guid simulationId, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<Position>> ListBySimulationAsync(Guid simulationId, CancellationToken cancellationToken);
}