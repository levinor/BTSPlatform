using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface IMarketDataRepository
{
    Task<IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>> ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken);
}