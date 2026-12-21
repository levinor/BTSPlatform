using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class BTSPlatformDbContext : DbContext
{
    /// <summary>
    /// Shadow concurrency token of the <see cref="TradingSimulation"/> aggregate. Every save that changes
    /// the aggregate (its row, its positions or new trades) increments it, so two operations that loaded
    /// the same simulation cannot silently overwrite each other's cash and positions.
    /// The check only applies when the simulation itself is tracked: always change positions and trades
    /// through the aggregate loaded with <c>GetForTradingAsync</c>, never on their own.
    /// </summary>
    public const string VersionProperty = "Version";

    public BTSPlatformDbContext(DbContextOptions<BTSPlatformDbContext> options)
        : base(options)
    {
    }

    public DbSet<TradingSimulation> TradingSimulations => Set<TradingSimulation>();
    public DbSet<Trade> Trades => Set<Trade>();
    public DbSet<Position> Positions => Set<Position>();
    public DbSet<Prediction> Predictions => Set<Prediction>();
    public DbSet<Signal> Signals => Set<Signal>();
    public DbSet<MarketData> MarketData => Set<MarketData>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BTSPlatformDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        BumpAggregateVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        BumpAggregateVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void BumpAggregateVersions()
    {
        ChangeTracker.DetectChanges();

        var touchedSimulationIds = ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => e.Entity switch
            {
                Position position => position.TradingSimulationId,
                Trade trade => trade.TradingSimulationId,
                _ => (Guid?)null
            })
            .Where(id => id is not null)
            .ToHashSet();

        foreach (var entry in ChangeTracker.Entries<TradingSimulation>())
        {
            var changed = entry.State == EntityState.Modified
                || (entry.State == EntityState.Unchanged && touchedSimulationIds.Contains(entry.Entity.Id));

            if (!changed)
            {
                continue;
            }

            var version = entry.Property<int>(VersionProperty);
            version.CurrentValue = version.OriginalValue + 1;
        }
    }
}
