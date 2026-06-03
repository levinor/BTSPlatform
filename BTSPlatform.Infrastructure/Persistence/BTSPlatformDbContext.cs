using BTSPlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BTSPlatform.Infrastructure.Persistence;

public sealed class BTSPlatformDbContext : DbContext
{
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
}