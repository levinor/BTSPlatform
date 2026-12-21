using BTSPlatform.Domain.Entities;

namespace BTSPlatform.Application.Abstractions.Persistence;

public interface IMarketDataRepository
{
    Task<IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>> ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken);
    Task AddRangeAsync(IEnumerable<BTSPlatform.Domain.Entities.MarketData> data, CancellationToken cancellationToken);
    Task<DateTime?> GetLatestTimestampAsync(Guid simulationId, CancellationToken cancellationToken);
}