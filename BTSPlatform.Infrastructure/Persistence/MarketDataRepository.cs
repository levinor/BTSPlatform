using BTSPlatform.Application.Abstractions.Persistence;
using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class MarketDataRepository : IMarketDataRepository
{
    private readonly BTSPlatformDbContext _dbContext;

    private static long ToUtcTicks(DateTime value)
    {
        return (value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc)).Ticks;
    }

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

    public async Task AddRangeAsync(IEnumerable<BTSPlatform.Domain.Entities.MarketData> data, CancellationToken cancellationToken)
    {
        var candidates = data
            .GroupBy(x => new { x.TradingSimulationId, TimestampTicks = ToUtcTicks(x.Timestamp) })
            .Select(g => g.First())
            .ToArray();

        if (candidates.Length == 0)
        {
            return;
        }

        var toInsert = new List<BTSPlatform.Domain.Entities.MarketData>(candidates.Length);

        foreach (var group in candidates.GroupBy(x => x.TradingSimulationId))
        {
            var minTimestamp = group.Min(x => x.Timestamp);
            var maxTimestamp = group.Max(x => x.Timestamp);

            var existingTicks = (await _dbContext.MarketData
                .AsNoTracking()
                .Where(m => m.TradingSimulationId == group.Key && m.Timestamp >= minTimestamp && m.Timestamp <= maxTimestamp)
                .Select(m => m.Timestamp)
                .ToListAsync(cancellationToken))
                .Select(ToUtcTicks)
                .ToHashSet();

            foreach (var item in group)
            {
                if (!existingTicks.Contains(ToUtcTicks(item.Timestamp)))
                {
                    toInsert.Add(item);
                }
            }
        }

        if (toInsert.Count == 0)
        {
            return;
        }

        await _dbContext.MarketData.AddRangeAsync(toInsert, cancellationToken);
    }

    public async Task<DateTime?> GetLatestTimestampAsync(Guid simulationId, CancellationToken cancellationToken)
    {
        return await _dbContext.MarketData
            .AsNoTracking()
            .Where(m => m.TradingSimulationId == simulationId)
            .OrderByDescending(m => m.Timestamp)
            .Select(m => (DateTime?)m.Timestamp)
            .FirstOrDefaultAsync(cancellationToken);
    }
}