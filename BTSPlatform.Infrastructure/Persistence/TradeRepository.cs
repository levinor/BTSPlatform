using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class TradeRepository : ITradeRepository
{
    private readonly BTSPlatformDbContext _dbContext;

    public TradeRepository(BTSPlatformDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Trade trade, CancellationToken cancellationToken)
    {
        await _dbContext.Trades.AddAsync(trade, cancellationToken);
    }

    public Task<Trade?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return _dbContext.Trades
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyCollection<Trade>> ListBySimulationAsync(Guid simulationId, int take, CancellationToken cancellationToken)
    {
        return await _dbContext.Trades
            .AsNoTracking()
            .Where(x => x.TradingSimulationId == simulationId)
            .OrderByDescending(x => x.Timestamp)
            .Take(take)
            .ToArrayAsync(cancellationToken);
    }
}