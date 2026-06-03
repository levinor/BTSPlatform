using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class PositionRepository : IPositionRepository
{
    private readonly BTSPlatformDbContext _dbContext;

    public PositionRepository(BTSPlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Position position, CancellationToken cancellationToken)
    {
        await _dbContext.Positions.AddAsync(position, cancellationToken);
    }

    public Task<Position?> GetOldestOpenBySimulationAsync(Guid simulationId, CancellationToken cancellationToken)
    {
        return _dbContext.Positions
            .Where(x => x.TradingSimulationId == simulationId && x.Status == PositionStatus.Open)
            .OrderBy(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Position>> ListOpenBySimulationAsync(Guid simulationId, CancellationToken cancellationToken)
    {
        return await _dbContext.Positions
            .AsNoTracking()
            .Where(x => x.TradingSimulationId == simulationId && x.Status == PositionStatus.Open)
            .OrderByDescending(x => x.Id)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Position>> ListBySimulationAsync(Guid simulationId, CancellationToken cancellationToken)
    {
        return await _dbContext.Positions
            .AsNoTracking()
            .Where(x => x.TradingSimulationId == simulationId)
            .ToArrayAsync(cancellationToken);
    }
}