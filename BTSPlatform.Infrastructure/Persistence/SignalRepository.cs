using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class SignalRepository : ISignalRepository
{
    private readonly BTSPlatformDbContext _dbContext;

    public SignalRepository(BTSPlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Signal signal, CancellationToken cancellationToken)
    {
        await _dbContext.Signals.AddAsync(signal, cancellationToken);
    }

    public async Task<IReadOnlyCollection<Signal>> ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken)
    {
        return await _dbContext.Signals
            .AsNoTracking()
            .Where(s => s.TradingSimulationId == simulationId)
            .OrderByDescending(s => s.Timestamp)
            .Take(take)
            .ToListAsync(cancellationToken);
    }
}