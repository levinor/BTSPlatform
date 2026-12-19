using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Domain.Entities;
using BTSPlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class TradingSimulationRepository : ITradingSimulationRepository
{
    private readonly BTSPlatformDbContext _dbContext;

    public TradingSimulationRepository(BTSPlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(TradingSimulation simulation, CancellationToken cancellationToken)
    {
        await _dbContext.TradingSimulations.AddAsync(simulation, cancellationToken);
    }

    public async Task<TradingSimulation?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _dbContext.TradingSimulations
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<TradingSimulation?> GetTrackedByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _dbContext.TradingSimulations
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyCollection<TradingSimulation>> ListAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.TradingSimulations
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedUtc)
            .Take(250)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<TradingSimulation>> ListByStatusAsync(SimulationStatus status, CancellationToken cancellationToken)
    {
        return await _dbContext.TradingSimulations
            .Where(x => x.Status == status)
            .OrderBy(x => x.CreatedUtc)
            .Take(250)
            .ToArrayAsync(cancellationToken);
    }
}