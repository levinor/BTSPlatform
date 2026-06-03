using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class MarketDataRepository : IMarketDataRepository
{
    private readonly BTSPlatformDbContext _dbContext;

    public MarketDataRepository(BTSPlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyCollection<BTSPlatform.Domain.Entities.MarketData>> ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken)
    {
        return await _dbContext.MarketData
            .AsNoTracking()
            .Where(m => m.TradingSimulationId == simulationId)
            .OrderByDescending(m => m.Timestamp)
            .Take(take)
            .ToListAsync(cancellationToken);
    }
}