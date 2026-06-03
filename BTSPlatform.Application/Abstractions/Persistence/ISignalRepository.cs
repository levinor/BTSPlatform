using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface ISignalRepository
{
    Task AddAsync(Signal signal, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<Signal>> ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken);
}